
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Health;
using eMarket.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace eMarket.UnitTests.Identity;

public sealed class CustomerHealthProfileModelTests
{
    [Fact]
    public void Model_ShouldConfigureCustomerHealthProfile()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=ModelValidation;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        using var context = new AppDbContext(options);

        var entity = context.Model.FindEntityType(
            typeof(CustomerHealthProfile));

        entity.Should().NotBeNull();

        entity!.FindProperty(nameof(CustomerHealthProfile.HasActiveConsent))
            .Should().NotBeNull();

        entity.FindProperty(nameof(CustomerHealthProfile.DietaryPreferences))
            .Should().NotBeNull();

        entity.FindProperty(nameof(CustomerHealthProfile.NutritionGoals))
            .Should().NotBeNull();

        entity.FindProperty(nameof(CustomerHealthProfile.DietaryPreferences))!
            .GetValueConverter()
            .Should().NotBeNull();

        entity.FindProperty(nameof(CustomerHealthProfile.NutritionGoals))!
            .GetValueConverter()
            .Should().NotBeNull();

        entity.GetForeignKeys()
            .Should()
            .ContainSingle(x => x.PrincipalEntityType.ClrType == typeof(User));
    }
}
