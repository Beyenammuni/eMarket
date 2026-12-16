using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Nutrition.Recipes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace eMarket.Infrastructure.Persistence.Configuraions.Nutrition;

public sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> builder)
    {
        builder.ToTable("Recipes"); builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.OwnerUserId).IsRequired();
        builder.HasIndex(x => x.OwnerUserId);
        builder.HasMany(x => x.Ingredients).WithOne().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Ingredients).HasField("_ingredients").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasOne(x => x.NutritionCalculation).WithOne().HasForeignKey<RecipeNutritionCalculation>(x => x.RecipeId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RecipeIngredientConfiguration : IEntityTypeConfiguration<RecipeIngredient>
{
    public void Configure(EntityTypeBuilder<RecipeIngredient> builder)
    {
        builder.ToTable("RecipeIngredients"); builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Quantity).HasPrecision(12, 3);
        builder.Property(x => x.Unit).HasConversion<int>();
        builder.Property(x => x.ProductId).HasConversion(x => x == null ? (Guid?)null : x.Value, x => x == null ? null : ProductId.Create(x.Value));
        builder.HasIndex(x => x.ProductId);
        builder.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class RecipeNutritionCalculationConfiguration : IEntityTypeConfiguration<RecipeNutritionCalculation>
{
    public void Configure(EntityTypeBuilder<RecipeNutritionCalculation> builder)
    {
        builder.ToTable("RecipeNutritionCalculations"); builder.HasKey(x => x.Id);
        builder.HasIndex(x => x.RecipeId).IsUnique();
        builder.Property(x => x.MethodVersion).HasMaxLength(40).IsRequired();
        builder.Property(x => x.EnergyKcalPerServing).HasPrecision(12, 3);
        builder.Property(x => x.ProteinGramsPerServing).HasPrecision(12, 3);
        builder.Property(x => x.CarbohydratesGramsPerServing).HasPrecision(12, 3);
        builder.Property(x => x.FatGramsPerServing).HasPrecision(12, 3);
        builder.Property(x => x.MissingIngredientIds).HasMaxLength(2000);
    }
}

public sealed class WeeklyMealPlanConfiguration : IEntityTypeConfiguration<WeeklyMealPlan>
{
    public void Configure(EntityTypeBuilder<WeeklyMealPlan> builder)
    {
        builder.ToTable("WeeklyMealPlans"); builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.OwnerUserId, x.WeekStart }).IsUnique();
        builder.HasMany(x => x.Entries).WithOne().HasForeignKey(x => x.WeeklyMealPlanId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Entries).HasField("_entries").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class MealPlanEntryConfiguration : IEntityTypeConfiguration<MealPlanEntry>
{
    public void Configure(EntityTypeBuilder<MealPlanEntry> builder)
    {
        builder.ToTable("MealPlanEntries"); builder.HasKey(x => x.Id);
        builder.Property(x => x.MealType).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => new { x.WeeklyMealPlanId, x.Date });
        builder.HasOne<Recipe>().WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.Restrict);
    }
}
