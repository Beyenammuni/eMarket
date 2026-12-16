using eMarket.SharedKernel.Results;
namespace eMarket.Domain.Identity
{
    public static class CustomerHealthProfileErrors
    {
        public static readonly Error UserNotAuthenticated = new(
            "HealthProfile.UserNotAuthenticated",
            "User must be authenticated.");
        public static readonly Error InvalidAllergen = new(
    "HealthProfile.InvalidAllergen",
    "The selected allergen is invalid.");
        public static readonly Error InvalidNutritionGoal = new(
    "HealthProfile.InvalidNutritionGoal",
    "One or more nutrition goals are invalid.");
        public static readonly Error ProfileNotFound = new(
            "HealthProfile.NotFound",
            "Customer health profile was not found.");
        public static readonly Error InvalidDietaryPreference = new(
    "HealthProfile.InvalidDietaryPreference",
    "One or more dietary preferences are invalid.");

        public static readonly Error ConsentRequired = new(
            "HealthProfile.ConsentRequired",
            "Active consent is required to manage health profile data.");

        public static readonly Error InvalidConsentVersion = new(
            "HealthProfile.InvalidConsentVersion",
            "Consent version is invalid.");
    }
}
