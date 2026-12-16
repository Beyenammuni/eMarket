namespace eMarket.Application.Nutrition.Allergens;

public enum AllergenSafetyStatus
{
    NoKnownConflict = 1,
    ContainsAllergen = 2,
    MayContainAllergen = 3,
    InsufficientInformation = 4,
    ConsentRequired = 5
}
