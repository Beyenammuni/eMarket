
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.SharedKernel.Common;

namespace eMarket.Domain.Identity.Health;

public sealed class CustomerHealthProfile : AggregateRoot<UserId>
{
    private readonly List<CustomerAllergy> _allergies = [];
    private List<DietaryPreference> _dietaryPreferences = [];
    private List<NutritionGoal> _nutritionGoals = [];

    public bool HasActiveConsent { get; private set; }
    public string? ConsentVersion { get; private set; }
    public DateTime? ConsentGrantedAt { get; private set; }
    public DateTime? ConsentRevokedAt { get; private set; }

    public IReadOnlyCollection<CustomerAllergy> Allergies => _allergies.AsReadOnly();
    public IReadOnlyCollection<DietaryPreference> DietaryPreferences => _dietaryPreferences.AsReadOnly();
    public IReadOnlyCollection<NutritionGoal> NutritionGoals => _nutritionGoals.AsReadOnly();

    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    private CustomerHealthProfile(UserId id)
    {
        Id = id;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public static CustomerHealthProfile Create(UserId userId)
    {
        ArgumentNullException.ThrowIfNull(userId);
        return new CustomerHealthProfile(userId);
    }

    public void GrantConsent(string consentVersion)
    {
        if (string.IsNullOrWhiteSpace(consentVersion))
            throw new ArgumentException("Consent version is required.", nameof(consentVersion));

        if (consentVersion.Length > 30)
            throw new ArgumentException("Consent version cannot exceed 30 characters.", nameof(consentVersion));

        HasActiveConsent = true;
        ConsentVersion = consentVersion.Trim();
        ConsentGrantedAt = DateTime.UtcNow;
        ConsentRevokedAt = null;

        Touch();
    }

    public void RevokeConsent()
    {
        HasActiveConsent = false;
        ConsentRevokedAt = DateTime.UtcNow;

        // Remove health-related information after consent is revoked.
        _allergies.Clear();
        _dietaryPreferences.Clear();
        _nutritionGoals.Clear();

        Touch();
    }

    public void AddAllergy(AllergenType allergen)
    {
        EnsureConsent();

        if (!Enum.IsDefined(allergen))
            throw new ArgumentOutOfRangeException(nameof(allergen));

        if (_allergies.Any(x => x.Allergen == allergen))
            return;

        _allergies.Add(new CustomerAllergy(allergen));
        Touch();
    }

    public void RemoveAllergy(AllergenType allergen)
    {
        EnsureConsent();

        var existing = _allergies.FirstOrDefault(x => x.Allergen == allergen);

        if (existing is null)
            return;

        _allergies.Remove(existing);
        Touch();
    }

    public void SetDietaryPreferences(IEnumerable<DietaryPreference> preferences)
    {
        EnsureConsent();
        ArgumentNullException.ThrowIfNull(preferences);

        var values = preferences.Distinct().ToList();

        if (values.Any(x => !Enum.IsDefined(x)))
            throw new ArgumentOutOfRangeException(nameof(preferences));

        _dietaryPreferences.Clear();
        _dietaryPreferences.AddRange(values);

        Touch();
    }

    public void SetNutritionGoals(IEnumerable<NutritionGoal> goals)
    {
        EnsureConsent();
        ArgumentNullException.ThrowIfNull(goals);

        var values = goals.Distinct().ToList();

        if (values.Any(x => !Enum.IsDefined(x)))
            throw new ArgumentOutOfRangeException(nameof(goals));

        _nutritionGoals.Clear();
        _nutritionGoals.AddRange(values);

        Touch();
    }

    private void EnsureConsent()
    {
        if (!HasActiveConsent)
            throw new InvalidOperationException(
                "Active customer consent is required to manage health profile data.");
    }

    private void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
    }
}

public sealed record CustomerAllergy(AllergenType Allergen);

public enum DietaryPreference
{
    Vegetarian = 1,
    Vegan = 2,
    Pescatarian = 3,
    GlutenFree = 4,
    LactoseFree = 5
}

public enum NutritionGoal
{
    BalancedNutrition = 1,
    ManageCalorieIntake = 2,
    IncreaseProtein = 3,
    IncreaseFiber = 4,
    ReduceAddedSugar = 5,
    ReduceSodium = 6
}
