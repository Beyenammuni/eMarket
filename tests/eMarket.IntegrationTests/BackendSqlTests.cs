using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Categories.ValueObjects;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Procurement;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using eMarket.Application.Identity.Auth.Commands.Login;
using eMarket.Application.Identity.Auth.Commands.RefreshToken;
using eMarket.Application.Identity.Auth.Commands.Logout;
using eMarket.Domain.Identity.Entities;
using eMarket.Domain.Identity.ValueObjects;
using eMarket.Infrastructure.Identity;
using Microsoft.Extensions.Configuration;
using eMarket.SharedKernel.Exceptions;
using eMarket.Api.Endpoints.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authentication;

namespace eMarket.IntegrationTests;

public sealed class BackendDatabase : IAsyncLifetime
{
    private readonly Guid session = Guid.NewGuid();
    private readonly string master = DisposableSqlServer.RequireConnection();
    private string Name => $"BackendChecks_{session:N}";
    private Guid? createdDatabase;

    public string Connection => new SqlConnectionStringBuilder(master)
    {
        InitialCatalog = Name,
        Pooling = false
    }.ConnectionString;

    public AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Connection).Options);

    public async Task InitializeAsync()
    {
        await using var admin = new SqlConnection(master);
        await admin.OpenAsync();
        await using var create = admin.CreateCommand();
        // No IF NOT EXISTS: never adopt a database created by another session.
        create.CommandText = $"CREATE DATABASE [{Name}];";
        await create.ExecuteNonQueryAsync();

        await using var db = Open();
        await db.Database.OpenConnectionAsync();
        await using var identity = db.Database.GetDbConnection().CreateCommand();
        identity.CommandText = """
            SELECT database_guid FROM sys.database_recovery_status
            WHERE database_id = DB_ID() AND DB_NAME() = @name;
            """;
        identity.Parameters.Add(new SqlParameter("@name", Name));
        createdDatabase = await identity.ExecuteScalarAsync() is Guid id && id != Guid.Empty
            ? id : throw new InvalidOperationException("Cannot verify fixture database identity. Leave it for inspection.");
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (createdDatabase is not Guid id)
            return;

        if (DisposableSqlServer.RequireConnection() != master ||
            new SqlConnectionStringBuilder(Connection).InitialCatalog != Name)
            throw new InvalidOperationException("Test target changed. Refusing cleanup.");

        await using var admin = new SqlConnection(master);
        await admin.OpenAsync();
        await using var cleanup = admin.CreateCommand();
        // Never evict other sessions. A changed identity or active connection blocks cleanup.
        cleanup.CommandText = """
            IF DB_NAME() <> N'master' OR NOT EXISTS (
                SELECT 1 FROM sys.database_recovery_status
                WHERE database_id > 4 AND database_id = DB_ID(@name)
                  AND DB_NAME(database_id) COLLATE Latin1_General_100_BIN2 = @name
                  AND database_guid = @id)
                THROW 51100, 'Fixture database identity mismatch. Cleanup refused.', 1;
            DECLARE @sql nvarchar(300) = N'DROP DATABASE ' + QUOTENAME(@name);
            EXEC sys.sp_executesql @sql;
            """;
        cleanup.Parameters.AddWithValue("@name", Name);
        cleanup.Parameters.AddWithValue("@id", id);
        await cleanup.ExecuteNonQueryAsync();
        createdDatabase = null;
    }
}

public sealed partial class BackendSqlTests(BackendDatabase database) : IClassFixture<BackendDatabase>
{
    private readonly IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string,string?> {
            ["Jwt:Key"] = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            ["Jwt:Issuer"] = "test", ["Jwt:Audience"] = "tests", ["Jwt:ExpirationInMinutes"] = "10",
            ["Payments:Provider"] = "Iyzico", ["Payments:Iyzico:BaseUrl"] = "https://test.invalid",
            ["Payments:Iyzico:ApiKey"] = "test", ["Payments:Iyzico:SecretKey"] = "test",
            ["Payments:AllowedReturnHosts:0"] = "shop.test", ["Payments:WebhookSecret"] = "test",
            ["ConnectionStrings:DefaultConnection"] = database.Connection,
            ["Cors:AllowedOrigins:0"] = "https://shop.test"
        }).Build();

    private static User Account(string name, string phone) => User.Register(
        FullName.Create("Demo","Person"), Email.Create(name+"@example.org"),
        PhoneNumber.Create(phone), name).Value!;

    [Fact]
    public async Task Rotation_OneWinner_ReplayClosesFamilyOnly_LogoutEndsAccess()
    {
        await using var db = database.Open();
        var user = Account("customerone","+905000000101");
        var hasher = new PasswordHasher();
        db.Users.Add(user);
        db.UserCredentials.Add(new UserCredential(user.Id, hasher.Hash("LocalTest!45")));
        db.UserRoleAssignments.Add(new UserRoleAssignment(user.Id, UserRole.Customer));
        await db.SaveChangesAsync();
        var jwt = new JwtService(config);
        var tokens = new RefreshTokenService();
        var login = new LoginCommandHandler(db, hasher, jwt, tokens);
        var command = new LoginCommand(user.Email.Value,"LocalTest!45");
        Assert.True((await login.Handle(command with { Password = "wrong" },default)).IsFailure);
        var first = (await login.Handle(command,default)).Value!;
        var second = (await login.Handle(command,default)).Value!;
        Assert.True(await db.RefreshTokens.AnyAsync(x => x.TokenHash == tokens.HashToken(first.RefreshToken)));
        async Task<bool> Authenticate(string token)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddIdentityServices(config);
            services.AddScoped(_ => database.Open());
            await using var provider = services.BuildServiceProvider();
            await using var scope = provider.CreateAsyncScope();
            var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.Request.Headers.Authorization = "Bearer " + token;
            return (await http.AuthenticateAsync("Bearer")).Succeeded;
        }
        Assert.True(await Authenticate(first.AccessToken));
        await using var left = database.Open();
        await using var right = database.Open();
        var responses = await Task.WhenAll(new[] { left, right }.Select(ctx =>
            new RefreshTokenCommandHandler(ctx,jwt,tokens).Handle(new(first.RefreshToken),default)));
        var next = Assert.Single(responses, x => x.IsSuccess).Value!;
        Assert.False(await Authenticate(next.AccessToken));
        await using var fresh = database.Open();
        var refresh = new RefreshTokenCommandHandler(fresh,jwt,tokens);
        Assert.True((await refresh.Handle(new(next.RefreshToken),default)).IsFailure);
        Assert.True(await Authenticate(second.AccessToken));
        var rotated = (await refresh.Handle(new(second.RefreshToken),default)).Value!;
        Assert.True(await Authenticate(rotated.AccessToken));
        var logout = new LogoutCommandHandler(fresh,tokens);
        Assert.True((await logout.Handle(new(second.RefreshToken),default)).IsSuccess);
        Assert.False(await Authenticate(rotated.AccessToken));

        var admin = new UserRoleAssignment(user.Id, UserRole.Admin);
        db.UserRoleAssignments.Add(admin);
        await db.SaveChangesAsync();
        var elevated = (await login.Handle(command,default)).Value!;
        Assert.True(await Authenticate(elevated.AccessToken));
        db.UserRoleAssignments.Remove(admin);
        await db.SaveChangesAsync();
        Assert.False(await Authenticate(elevated.AccessToken));
        var downgraded = (await refresh.Handle(new(elevated.RefreshToken),default)).Value!;
        Assert.True(await Authenticate(downgraded.AccessToken));
        Assert.True((await refresh.Handle(new(rotated.RefreshToken),default)).IsFailure);
    }

    [Theory]
    [InlineData("https://shop.test",true)]
    [InlineData("https://other.test",false)]
    [InlineData("null",false)]
    [InlineData("",false)]
    public async Task CookieOriginPolicy(string origin,bool expected)
    {
        var http = new DefaultHttpContext();
        http.Request.Headers.Origin = origin;
        http.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        var result = await new AuthOriginFilter(config).InvokeAsync(
            EndpointFilterInvocationContext.Create(http), _ => ValueTask.FromResult<object?>(true));
        Assert.Equal(expected, result is true);
        if (!expected) Assert.Equal(403, Assert.IsType<StatusCodeHttpResult>(result).StatusCode);
    }

    private sealed class Principal(UserId id, string role) : ICurrentUser, ISellerPlanFeatureService
    {
        public UserId? UserId => id;
        public BusinessId? BusinessId => null;
        public string? Email => null;
        public bool IsAuthenticated => true;
        public IReadOnlyCollection<string> Roles => [role];
        public BusinessRole? BusinessRole => null;
        public bool IsInRole(string value) => role == value;
        public Task<bool> HasFeatureAsync(Guid businessId,string featureCode,CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }

    private static Business Store(User owner,string name) => Business.Create(BusinessName.Create(name),
        BusinessType.Grocery,BusinessMerchantDetails.Create(MerchantType.Personal,name,"12345678901",null,null,
        owner.Email.Value,owner.PhoneNumber.Value,"Supplier Test Address","Batman","Türkiye","TR000000000000000000000000").Value!, owner.Id).Value!;

    [Fact]
    public async Task TwoBusinesses_MembershipAndBranchScopeAreBothRequired()
    {
        await using var db = database.Open();
        var alice = Account("sellerone","+905000000102");
        var bob = Account("sellertwo","+905000000103");
        db.Users.AddRange(alice,bob);
        var a = Store(alice,"Alpha Store");
        var b = Store(bob,"Bravo Store");
        db.Businesses.AddRange(a,b);
        Branch AddBranch(Business business) => Branch.Create(business.Id,"Main Branch","Sample Address",
            "Batman","Merkez",business.MerchantDetails.PhoneNumber,null,null,true).Value!;
        var own = AddBranch(a);
        var foreign = AddBranch(b);
        db.Branches.AddRange(own,foreign);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        MerchantReplenishmentPlanningService Planner(User user,string role)
        {
            var current = new Principal(user.Id,role);
            return new(db,current,new BusinessAuthorization(db,current,current));
        }
        var planner = Planner(alice,"Seller");
        await planner.PlanAsync(a.Id.Value,own.Id.Value);
        await Planner(bob,"Seller").PlanAsync(b.Id.Value,foreign.Id.Value);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => planner.PlanAsync(a.Id.Value,foreign.Id.Value));
        foreach (var role in new[] { "Seller","StoreManager","DeliveryDriver","Customer" })
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Planner(alice,role).PlanAsync(b.Id.Value,foreign.Id.Value));
        await Planner(alice,"Admin").PlanAsync(b.Id.Value,foreign.Id.Value);
        await Planner(alice,"SuperAdmin").PlanAsync(b.Id.Value,foreign.Id.Value);
    }

    [Fact]
    public async Task LastUnit_TwoConcurrentReservations_OnlyOneCommit()
    {
        await using var db = database.Open();
        var owner = Account("stockowner","+905000000104");
        var shop = Store(owner,"Inventory Store");
        var branch = Branch.Create(shop.Id,"Stock Branch","Sample Address","Batman","Merkez",
            owner.PhoneNumber.Value,null,null,true).Value!;
        var category = Category.Create(shop.Id.Value, CategoryName.Create("Stock Category")).Value!;
        var product = Product.Create(shop.Id,category.Id,ProductName.Create("Last Unit"),
            ProductDescription.Create("Inventory concurrency fixture"), Money.Create(10,Currency.TRY),Sku.Create("SKU-LAST")).Value!;
        var stock = BranchInventory.Create(branch.Id,product.Id,null,1);
        db.AddRange(owner,shop,branch,category,product,stock);
        await db.SaveChangesAsync();
        await using var left = database.Open();
        await using var right = database.Open();
        foreach (var ctx in new[]{left,right})
            (await ctx.BranchInventories.SingleAsync(x=>x.Id==stock.Id)).ReserveStock(1);
        async Task<bool> Commit(AppDbContext ctx)
        {
            try { await ctx.SaveChangesAsync(); return true; }
            catch (ConcurrencyException) { return false; }
        }
        var commits = await Task.WhenAll(Commit(left),Commit(right));
        Assert.Equal(1, commits.Count(x=>x));
        var loaded = await eMarket.Application.Sales.Orders.Commands.CreateOrder.CreateOrderCommandHandler
            .LoadCheckoutProductsAsync(db, [product.Id, ProductId.New()], default);
        Assert.Equal(product.Id, Assert.Single(loaded).Key);
        var today = DateTime.UtcNow.Date;
        db.MerchantInventoryAvailabilityObservations.Add(
            eMarket.Domain.AI.Retail.MerchantInventoryAvailabilityObservation.Create(
                shop.Id.Value,branch.Id.Value,product.Id.Value,null,today.AddDays(-1),1,1,0,0,"PosImport","demo-observation"));
        await db.SaveChangesAsync();
        var reports = new eMarket.Infrastructure.Persistence.Repositories.MerchantAnalyticsRepository(db);
        Assert.Equal(product.Id.Value, Assert.Single(await reports.GetCensoredProductsAsync(
            shop.Id.Value,branch.Id.Value,today.AddDays(-2),today,default)));
        Assert.Empty(await reports.GetCensoredProductsAsync(Guid.NewGuid(),null,today.AddDays(-2),today,default));
        await db.Entry(stock).ReloadAsync();
        Assert.Equal(0,stock.AvailableQuantity);
        Assert.Equal(1,stock.ReservedQuantity);
    }
}
