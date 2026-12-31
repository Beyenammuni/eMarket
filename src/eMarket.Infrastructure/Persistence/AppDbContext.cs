using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.AI;
using eMarket.Domain.AI.Retail;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products.Options;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using eMarket.Domain.Identity.Health;
using eMarket.Domain.Identity.Wishlist;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Notifications.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.Domain.Promotions.Entities;
using eMarket.Domain.Sales.Carts;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Subscriptions;
using eMarket.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using System.Data;
namespace eMarket.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
    ,IBusinessDbContext,
    ICatalogDbContext,
    IIdentityDbContext,
    ISubscriptionDbContext,
    IReportsDbContext,
    INotificationDbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<MerchantAiUsageEvent> MerchantAiUsageEvents => Set<MerchantAiUsageEvent>();
    public DbSet<MerchantDailyCloseout> MerchantDailyCloseouts => Set<MerchantDailyCloseout>();
    public DbSet<MerchantDailySalesObservation> MerchantDailySalesObservations => Set<MerchantDailySalesObservation>();
    public DbSet<MerchantInventoryAvailabilityObservation> MerchantInventoryAvailabilityObservations => Set<MerchantInventoryAvailabilityObservation>();
    public DbSet<MerchantUnfulfilledDemandEvent> MerchantUnfulfilledDemandEvents => Set<MerchantUnfulfilledDemandEvent>();
    public DbSet<UserAddress> UserAddresses => Set<UserAddress>();
    public DbSet<CustomerWishlistItem> CustomerWishlistItems => Set<CustomerWishlistItem>();
    public DbSet<Business> Businesses => Set<Business>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<PaymentRefund> PaymentRefunds => Set<PaymentRefund>();
    public DbSet<MarketplaceItemApproval> MarketplaceItemApprovals => Set<MarketplaceItemApproval>();

    public DbSet<BusinessMember> BusinessMembers => Set<BusinessMember>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<ProducerSupplyOffer> ProducerSupplyOffers => Set<ProducerSupplyOffer>();
    public DbSet<ProducerSupplyOfferBranchCoverage> ProducerSupplyOfferBranchCoverages => Set<ProducerSupplyOfferBranchCoverage>();
    public DbSet<SupplierPurchaseOrder> SupplierPurchaseOrders => Set<SupplierPurchaseOrder>();
    public DbSet<SupplierPurchaseOrderReceipt> SupplierPurchaseOrderReceipts => Set<SupplierPurchaseOrderReceipt>();
    public DbSet<SupplierPurchaseOrderEtaRevision> SupplierPurchaseOrderEtaRevisions => Set<SupplierPurchaseOrderEtaRevision>();
    public DbSet<B2BCommissionPolicy> B2BCommissionPolicies => Set<B2BCommissionPolicy>();
    public DbSet<PlatformRevenueLedgerEntry> PlatformRevenueLedgerEntries => Set<PlatformRevenueLedgerEntry>();
    public DbSet<IyzicoSettlementBatch> IyzicoSettlementBatches => Set<IyzicoSettlementBatch>();
    public DbSet<IyzicoSettlementLine> IyzicoSettlementLines => Set<IyzicoSettlementLine>();

    public DbSet<BranchInventory> BranchInventories
    => Set<BranchInventory>();
    public DbSet<InventoryLot> InventoryLots => Set<InventoryLot>();
    public DbSet<InventoryWriteOff> InventoryWriteOffs => Set<InventoryWriteOff>();
    public DbSet<OrderLotAllocation> OrderLotAllocations => Set<OrderLotAllocation>();
    public DbSet<ProductNutritionProfile> ProductNutritionProfiles
    => Set<ProductNutritionProfile>();
    public DbSet<BusinessActivityLog> BusinessActivityLogs
    => Set<BusinessActivityLog>();
    public DbSet<BusinessMemberPermission> BusinessMemberPermissions
    => Set<BusinessMemberPermission>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductOptionGroup> ProductOptionGroups => Set<ProductOptionGroup>();
    public DbSet<ProductOption> ProductOptions => Set<ProductOption>();
    public DbSet<Promotion> Promotions => Set<Promotion>();

    public DbSet<PromotionItem> PromotionItems => Set<PromotionItem>();
    public DbSet<Domain.Identity.Entities.UserCredential> UserCredentials => Set<Domain.Identity.Entities.UserCredential>();
    public DbSet<Domain.Identity.Entities.PasswordResetToken> PasswordResetTokens => Set<Domain.Identity.Entities.PasswordResetToken>();
    public DbSet<Domain.Identity.Entities.UserRoleAssignment> UserRoleAssignments => Set<Domain.Identity.Entities.UserRoleAssignment>();
    public DbSet<SellerPlan> SellerPlans => Set<SellerPlan>();
    public DbSet<SellerPlanSubscription> SellerPlanSubscriptions
        => Set<SellerPlanSubscription>();
    public DbSet<SellerPlanPayment> SellerPlanPayments
    => Set<SellerPlanPayment>();
    public DbSet<SellerPlanRefund> SellerPlanRefunds => Set<SellerPlanRefund>();
    public DbSet<SellerPlanFeature> SellerPlanFeatures
    => Set<SellerPlanFeature>();
    public DbSet<ProductAllergen> ProductAllergens
    => Set<ProductAllergen>();
    public DbSet<CustomerHealthProfile> CustomerHealthProfiles
    => Set<CustomerHealthProfile>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();
    public DbSet<RecipeNutritionCalculation> RecipeNutritionCalculations => Set<RecipeNutritionCalculation>();
    public DbSet<WeeklyMealPlan> WeeklyMealPlans => Set<WeeklyMealPlan>();
    public DbSet<MealPlanEntry> MealPlanEntries => Set<MealPlanEntry>();
    public async Task ExecuteInSerializableTransactionAsync(
    Func<CancellationToken, Task> operation,
    CancellationToken cancellationToken = default)
    {
        await using var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            await operation(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyException();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(AppDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
