
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Catalog.Nutrition;

public sealed class ProductNutritionProfileConfiguration
    : IEntityTypeConfiguration<ProductNutritionProfile>
{
    public void Configure(
        EntityTypeBuilder<ProductNutritionProfile> builder)
    {
        builder.ToTable("ProductNutritionProfiles");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.ProductId)
            .HasConversion(
                id => id.Value,
                value => ProductId.Create(value))
            .IsRequired();

        builder.HasIndex(x => x.ProductId)
            .IsUnique();

        builder.Property(x => x.MeasurementBasis)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.ProductCategory)
    .HasConversion<int>()
    .HasDefaultValue(NutritionProductCategory.Other)
    .IsRequired();

        builder.Property(x => x.FruitVegetableLegumePercentage)
    .HasPrecision(5, 2);

        builder.Property(x => x.ContainsNonNutritiveSweeteners);
        builder.Property(x => x.IsWater);
        // Macronutrients and energy

        builder.Property(x => x.EnergyKcal)
            .HasPrecision(10, 2);

        builder.Property(x => x.Protein)
            .HasPrecision(10, 2);

        builder.Property(x => x.Carbohydrates)
            .HasPrecision(10, 2);

        builder.Property(x => x.Sugars)
            .HasPrecision(10, 2);

        builder.Property(x => x.AddedSugars)
            .HasPrecision(10, 2);

        builder.Property(x => x.Fat)
            .HasPrecision(10, 2);

        builder.Property(x => x.SaturatedFat)
            .HasPrecision(10, 2);

        builder.Property(x => x.TransFat)
            .HasPrecision(10, 2);

        builder.Property(x => x.Fiber)
            .HasPrecision(10, 2);

        // Salt

        builder.Property(x => x.Salt)
            .HasPrecision(10, 3);

        // Minerals and cholesterol (mg)

        builder.Property(x => x.SodiumMg)
            .HasPrecision(10, 2);

        builder.Property(x => x.PotassiumMg)
            .HasPrecision(10, 2);

        builder.Property(x => x.PhosphorusMg)
            .HasPrecision(10, 2);

        builder.Property(x => x.CholesterolMg)
            .HasPrecision(10, 2);

        // Ingredients and data source

        builder.Property(x => x.Ingredients)
            .HasMaxLength(4000);

        builder.Property(x => x.DataSource)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.SourceProductId)
            .HasMaxLength(100);

        builder.Property(x => x.SourceUrl)
            .HasMaxLength(500);

        // Verification

        builder.Property(x => x.IsVerified)
            .HasDefaultValue(false);

        builder.Property(x => x.VerifiedByUserId);

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        // Product relationship

        builder.HasOne<Product>()
            .WithOne(x => x.NutritionProfile)
            .HasForeignKey<ProductNutritionProfile>(
                x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
