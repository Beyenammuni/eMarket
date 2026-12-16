
using System.Text.Json;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Health;
using eMarket.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace eMarket.Infrastructure.Persistence.Configurations.Identity;

public sealed class CustomerHealthProfileConfiguration
    : IEntityTypeConfiguration<CustomerHealthProfile>
{
    public void Configure(EntityTypeBuilder<CustomerHealthProfile> builder)
    {
        builder.ToTable("CustomerHealthProfiles");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasConversion(
                new StronglyTypedIdConverter<UserId>(UserId.Create))
            .Metadata.SetValueComparer(
                new StronglyTypedIdComparer<UserId>());

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.HasOne<User>()
            .WithOne()
            .HasForeignKey<CustomerHealthProfile>(x => x.Id)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property(x => x.HasActiveConsent)
            .IsRequired();

        builder.Property(x => x.ConsentVersion)
            .HasMaxLength(30);

        builder.Property(x => x.ConsentGrantedAt);
        builder.Property(x => x.ConsentRevokedAt);

        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.OwnsMany(x => x.Allergies, allergy =>
        {
            allergy.ToTable("CustomerHealthProfileAllergies");

            allergy.WithOwner()
                .HasForeignKey("UserId");

            allergy.Property<int>("Id")
                .ValueGeneratedOnAdd();

            allergy.HasKey("Id");

            allergy.Property(x => x.Allergen)
                .HasConversion<int>()
                .IsRequired();

            allergy.Property<UserId>("UserId")
                .HasConversion(
                    new StronglyTypedIdConverter<UserId>(UserId.Create))
                .Metadata.SetValueComparer(
                    new StronglyTypedIdComparer<UserId>());

            allergy.HasIndex("UserId", nameof(CustomerAllergy.Allergen))
                .IsUnique();
        });

        builder.Navigation(x => x.Allergies)
            .HasField("_allergies")
            .UsePropertyAccessMode(PropertyAccessMode.Field);



        builder.Property(x => x.DietaryPreferences)
            .HasField("_dietaryPreferences")
            .HasConversion(
                new ValueConverter<IReadOnlyCollection<DietaryPreference>, string>(
                    value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                    value => JsonSerializer.Deserialize<List<DietaryPreference>>(
                        value, (JsonSerializerOptions?)null)
                        ?? new List<DietaryPreference>()))
            .HasMaxLength(1000)
            .Metadata.SetValueComparer(
                new ValueComparer<IReadOnlyCollection<DietaryPreference>>(
                    (left, right) => left.SequenceEqual(right),
                    value => value.Aggregate(
                        0, (hash, item) => HashCode.Combine(hash, item)),
                    value => (IReadOnlyCollection<DietaryPreference>)value.ToList()));

        builder.Property(x => x.NutritionGoals)
            .HasField("_nutritionGoals")
            .HasConversion(
                new ValueConverter<IReadOnlyCollection<NutritionGoal>, string>(
                    value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                    value => JsonSerializer.Deserialize<List<NutritionGoal>>(
                        value, (JsonSerializerOptions?)null)
                        ?? new List<NutritionGoal>()))
            .HasMaxLength(1000)
            .Metadata.SetValueComparer(
                new ValueComparer<IReadOnlyCollection<NutritionGoal>>(
                    (left, right) => left.SequenceEqual(right),
                    value => value.Aggregate(
                        0, (hash, item) => HashCode.Combine(hash, item)),
                    value => (IReadOnlyCollection<NutritionGoal>)value.ToList()));


        builder.Ignore(x => x.DomainEvents);
    }
}
