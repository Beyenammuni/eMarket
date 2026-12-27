using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configurations.Catalog;

public sealed class ProductConfiguration
    : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasConversion(
                id => id.Value,
                value => ProductId.Create(value));

        builder.Property(x => x.Name)
            .HasConversion(
                x => x.Value,
                value => ProductName.Create(value))
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasConversion(
                x => x.Value,
                value => ProductDescription.Create(value))
            .HasMaxLength(4000);

        builder.OwnsOne(x => x.Price, price =>
        {
            price.Property(p => p.Amount)
                .HasColumnName("Price")
                .HasPrecision(18, 2);

            price.Property(p => p.Currency)
                .HasColumnName("Currency")
                .HasMaxLength(3);
        });
        builder.HasQueryFilter(
          x => !x.IsDeleted);

        builder.Property(x => x.Sku)
            .HasConversion(
                x => x.Value,
                value => Sku.Create(value))
            .HasMaxLength(50);

        builder.HasIndex(x=>x.Sku)
            .IsUnique();

        builder.Property(x => x.CategoryId)
            .HasConversion(
                id => id.Value,
                value => CategoryId.Create(value));

        builder.Property(x => x.Status)
            .HasConversion<int>();
        builder.Property(x => x.BusinessId)
    .HasConversion(
        id => id.Value,
        value => BusinessId.Create(value));

        builder.HasIndex(x => new
        {
            x.BusinessId,
            x.Name
        });
        builder.HasIndex(x => x.CategoryId);

        builder.HasIndex(x => x.Status);
        builder.HasOne<Category>()
    .WithMany()
    .HasForeignKey(x => x.CategoryId)
    .OnDelete(DeleteBehavior.Restrict);

        builder.Property(x => x.StockQuantity).HasDefaultValue(0);

        builder.OwnsOne(x => x.Package, package =>
        {
            package.Property(x => x.NetAmount).HasColumnName("PackageNetAmount").HasPrecision(12, 3);
            package.Property(x => x.Unit).HasColumnName("PackageUnit").HasConversion<int>();
            package.Property(x => x.UnitsPerPackage).HasColumnName("PackageUnitsPerPackage");
            package.Property(x => x.EdibleFraction).HasColumnName("PackageEdibleFraction").HasPrecision(5, 4);
        });
        builder.Navigation(x => x.Package).IsRequired(false);

        builder.Property(x => x.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();

        builder.Property(x => x.CreatedAt);
        builder.HasMany(x => x.Variants)
    .WithOne()
    .HasForeignKey(x => x.ProductId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Images)
            .WithOne()
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Images)
            .HasField("_images")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(x => x.Allergens)
    .WithOne()
    .HasForeignKey(x => x.ProductId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.Property(x => x.AllergenInformationStatus)
    .HasConversion<int>()
    .HasDefaultValue(AllergenInformationStatus.Unknown)
    .IsRequired();

        builder.Navigation(x => x.Allergens)
            .HasField("_allergens")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(x => x.DietaryClassifications)
    .UsePropertyAccessMode(PropertyAccessMode.Property);

        builder.Navigation(x => x.Variants)
            .HasField("_variants")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(x => x.OptionGroups)
    .WithOne()
    .HasForeignKey(x => x.ProductId)
    .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(x => x.DietaryClassifications)
    .WithOne()
    .HasForeignKey(x => x.ProductId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.OptionGroups)
            .HasField("_optionGroups")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(x => x.DomainEvents);
    }
}
