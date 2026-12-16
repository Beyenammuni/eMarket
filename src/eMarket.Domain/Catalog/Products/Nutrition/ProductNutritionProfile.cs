
namespace eMarket.Domain.Catalog.Products.Nutrition;

public sealed class ProductNutritionProfile
{
    private ProductNutritionProfile()
    {
    }

    private ProductNutritionProfile(
        Guid id,
        ProductId productId,
        NutritionMeasurementBasis measurementBasis,
        NutritionProductCategory productCategory,
        decimal? energyKcal,
        decimal? protein,
        decimal? carbohydrates,
        decimal? sugars,
        decimal? addedSugars,
        decimal? fat,
        decimal? saturatedFat,
        decimal? transFat,
        decimal? fiber,
        decimal? salt,
        decimal? sodiumMg,
        decimal? potassiumMg,
        decimal? phosphorusMg,
        decimal? cholesterolMg,
        string? ingredients,
        string dataSource,
        decimal? fruitVegetableLegumePercentage,
        bool? containsNonNutritiveSweeteners,
        bool? isWater
        )
    {
        Id = id;
        ProductId = productId;
        MeasurementBasis = measurementBasis;
        ProductCategory = productCategory;
        EnergyKcal = energyKcal;
        Protein = protein;
        Carbohydrates = carbohydrates;
        Sugars = sugars;
        AddedSugars = addedSugars;
        Fat = fat;
        SaturatedFat = saturatedFat;
        TransFat = transFat;
        Fiber = fiber;
        Salt = salt;
        SodiumMg = sodiumMg;
        PotassiumMg = potassiumMg;
        PhosphorusMg = phosphorusMg;
        CholesterolMg = cholesterolMg;

        Ingredients = ingredients;
        DataSource = dataSource;

        IsVerified = false;
        CreatedAt = DateTime.UtcNow;
        FruitVegetableLegumePercentage = fruitVegetableLegumePercentage;
        ContainsNonNutritiveSweeteners = containsNonNutritiveSweeteners;
        IsWater = isWater;

    }

    public Guid Id { get; private set; }

    public ProductId ProductId { get; private set; } = default!;

    public NutritionMeasurementBasis MeasurementBasis { get; private set; }
    public NutritionProductCategory ProductCategory { get; private set; }
    = NutritionProductCategory.Other;

    // Nutritional values per 100g or 100ml.
    // Null means the value is unknown or was not provided.

    public decimal? EnergyKcal { get; private set; }

    public decimal? Protein { get; private set; }

    public decimal? Carbohydrates { get; private set; }

    public decimal? Sugars { get; private set; }

    public decimal? AddedSugars { get; private set; }

    public decimal? Fat { get; private set; }

    public decimal? SaturatedFat { get; private set; }

    public decimal? TransFat { get; private set; }

    public decimal? Fiber { get; private set; }

    public decimal? Salt { get; private set; }

    // Mineral and cholesterol values are measured in milligrams.

    public decimal? SodiumMg { get; private set; }

    public decimal? PotassiumMg { get; private set; }

    public decimal? PhosphorusMg { get; private set; }

    public decimal? CholesterolMg { get; private set; }

    public string? Ingredients { get; private set; }

    public string DataSource { get; private set; } = string.Empty;
    public bool HasManualOverrides { get; private set; }
    public string? SourceProductId { get; private set; }

    public string? SourceUrl { get; private set; }

    public DateTime? SourceRetrievedAtUtc { get; private set; }

    public DateTime? LastImportedAtUtc { get; private set; }

    public bool IsVerified { get; private set; }

    public DateTime? LastVerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }
    public decimal? FruitVegetableLegumePercentage { get; private set; }

    public bool? ContainsNonNutritiveSweeteners { get; private set; }

    /// <summary>True only when a trusted source explicitly classifies this beverage as water.</summary>
    public bool? IsWater { get; private set; }

    public static ProductNutritionProfile Create(
        ProductId productId,
        NutritionMeasurementBasis measurementBasis,
        NutritionProductCategory productCategory,
        decimal? energyKcal,
        decimal? protein,
        decimal? carbohydrates,
        decimal? sugars,
        decimal? addedSugars,
        decimal? fat,
        decimal? saturatedFat,
        decimal? transFat,
        decimal? fiber,
        decimal? salt,
        decimal? sodiumMg,
        decimal? potassiumMg,
        decimal? phosphorusMg,
        decimal? cholesterolMg,
        string? ingredients,
        string dataSource,
        decimal? fruitVegetableLegumePercentage,
        bool? containsNonNutritiveSweeteners,
        bool? isWater = null)
    {
        ArgumentNullException.ThrowIfNull(productId);

        ValidateNutritionalValues(
            energyKcal,
            protein,
            carbohydrates,
            sugars,
            addedSugars,
            fat,
            saturatedFat,
            transFat,
            fiber,
            salt,
            sodiumMg,
            potassiumMg,
            phosphorusMg,
            cholesterolMg);

        ValidateMeasurementBasis(measurementBasis);
        ValidateProductCategory(productCategory);
        ValidateDataSource(dataSource);
        ValidateIngredients(ingredients);
        ValidateNutriScoreInputs(fruitVegetableLegumePercentage);

        return new ProductNutritionProfile(
            Guid.NewGuid(),
            productId,
            measurementBasis,
            productCategory,
            energyKcal,
            protein,
            carbohydrates,
            sugars,
            addedSugars,
            fat,
            saturatedFat,
            transFat,
            fiber,
            salt,
            sodiumMg,
            potassiumMg,
            phosphorusMg,
            cholesterolMg,
            ingredients?.Trim(),
            dataSource.Trim(),
            fruitVegetableLegumePercentage,
            containsNonNutritiveSweeteners,
            isWater);
    }
    private static void ValidateProductCategory(
    NutritionProductCategory productCategory)
    {
        if (!Enum.IsDefined(productCategory))
        {
            throw new ArgumentOutOfRangeException(
                nameof(productCategory));
        }
    }

    public void Verify(Guid verifiedByUserId)
    {
        if (verifiedByUserId == Guid.Empty)
        {
            throw new ArgumentException(
                "A verifier user ID is required.",
                nameof(verifiedByUserId));
        }

        IsVerified = true;
        LastVerifiedAt = DateTime.UtcNow;
        VerifiedByUserId = verifiedByUserId;
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetImportProvenance(
        string? sourceProductId,
        string? sourceUrl,
        DateTime? sourceRetrievedAtUtc)
    {
        if (sourceProductId?.Length > 100)
            throw new ArgumentException(
                "External product ID cannot exceed 100 characters.",
                nameof(sourceProductId));

        if (sourceUrl is not null &&
            (sourceUrl.Length > 500 ||
             !Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri) ||
             (uri.Scheme != Uri.UriSchemeHttp &&
              uri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new ArgumentException(
                "Source URL must be a valid HTTP or HTTPS URL up to 500 characters.",
                nameof(sourceUrl));
        }

        if (sourceRetrievedAtUtc is not null &&
            sourceRetrievedAtUtc.Value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException(
                "Source retrieval time must be UTC.",
                nameof(sourceRetrievedAtUtc));
        }

        SourceProductId = string.IsNullOrWhiteSpace(sourceProductId)
            ? null
            : sourceProductId.Trim();
        SourceUrl = sourceUrl;
        SourceRetrievedAtUtc = sourceRetrievedAtUtc;
        LastImportedAtUtc = DateTime.UtcNow;
    }

    public void Update(
        NutritionMeasurementBasis measurementBasis,
        NutritionProductCategory productCategory,
        decimal? energyKcal,
        decimal? protein,
        decimal? carbohydrates,
        decimal? sugars,
        decimal? addedSugars,
        decimal? fat,
        decimal? saturatedFat,
        decimal? transFat,
        decimal? fiber,
        decimal? salt,
        decimal? sodiumMg,
        decimal? potassiumMg,
        decimal? phosphorusMg,
        decimal? cholesterolMg,
        string? ingredients,
        string dataSource,
        decimal? fruitVegetableLegumePercentage,
        bool? containsNonNutritiveSweeteners,
        bool? isWater = null)
    {
        // Validate everything before changing the current state.

        ValidateNutritionalValues(
            energyKcal,
            protein,
            carbohydrates,
            sugars,
            addedSugars,
            fat,
            saturatedFat,
            transFat,
            fiber,
            salt,
            sodiumMg,
            potassiumMg,
            phosphorusMg,
            cholesterolMg);

        ValidateMeasurementBasis(measurementBasis);
        ValidateDataSource(dataSource);
        ValidateIngredients(ingredients);
        ValidateProductCategory(productCategory);
        ValidateNutriScoreInputs(fruitVegetableLegumePercentage);
        MeasurementBasis = measurementBasis;
        ProductCategory = productCategory;
        EnergyKcal = energyKcal;
        Protein = protein;
        Carbohydrates = carbohydrates;
        Sugars = sugars;
        AddedSugars = addedSugars;
        Fat = fat;
        SaturatedFat = saturatedFat;
        TransFat = transFat;
        Fiber = fiber;
        Salt = salt;
        SodiumMg = sodiumMg;
        PotassiumMg = potassiumMg;
        PhosphorusMg = phosphorusMg;
        CholesterolMg = cholesterolMg;

        Ingredients = ingredients?.Trim();
        DataSource = dataSource.Trim();

        SourceProductId = null;
        SourceUrl = null;
        SourceRetrievedAtUtc = null;
        LastImportedAtUtc = null;

        IsVerified = false;
        LastVerifiedAt = null;
        VerifiedByUserId = null;
        UpdatedAt = DateTime.UtcNow;
        FruitVegetableLegumePercentage = fruitVegetableLegumePercentage;
        ContainsNonNutritiveSweeteners = containsNonNutritiveSweeteners;
        IsWater = isWater;
    }

    private static void ValidateNutritionalValues(
        decimal? energyKcal,
        decimal? protein,
        decimal? carbohydrates,
        decimal? sugars,
        decimal? addedSugars,
        decimal? fat,
        decimal? saturatedFat,
        decimal? transFat,
        decimal? fiber,
        decimal? salt,
        decimal? sodiumMg,
        decimal? potassiumMg,
        decimal? phosphorusMg,
        decimal? cholesterolMg)
    {
        if (energyKcal is < 0 ||
            protein is < 0 ||
            carbohydrates is < 0 ||
            sugars is < 0 ||
            addedSugars is < 0 ||
            fat is < 0 ||
            saturatedFat is < 0 ||
            transFat is < 0 ||
            fiber is < 0 ||
            salt is < 0 ||
            sodiumMg is < 0 ||
            potassiumMg is < 0 ||
            phosphorusMg is < 0 ||
            cholesterolMg is < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(energyKcal),
                "Nutritional values cannot be negative.");
        }
    }

    private static void ValidateMeasurementBasis(
        NutritionMeasurementBasis measurementBasis)
    {
        if (!Enum.IsDefined(measurementBasis))
        {
            throw new ArgumentOutOfRangeException(
                nameof(measurementBasis));
        }
    }
    public void MarkAsManuallyOverridden()
    {
        HasManualOverrides = true;

        // Manual changes invalidate any previous verification.
        IsVerified = false;
        LastVerifiedAt = null;
        VerifiedByUserId = null;

        UpdatedAt = DateTime.UtcNow;
    }
    private static void ValidateDataSource(string dataSource)
    {
        if (string.IsNullOrWhiteSpace(dataSource))
        {
            throw new ArgumentException(
                "Data source is required.",
                nameof(dataSource));
        }

        if (dataSource.Trim().Length > 100)
        {
            throw new ArgumentException(
                "Data source cannot exceed 100 characters.",
                nameof(dataSource));
        }
    }

    private static void ValidateIngredients(string? ingredients)
    {
        if (ingredients?.Length > 4000)
        {
            throw new ArgumentException(
                "Ingredients cannot exceed 4000 characters.",
                nameof(ingredients));
        }
    }
    private static void ValidateNutriScoreInputs(
    decimal? fruitVegetableLegumePercentage)
    {
        if (fruitVegetableLegumePercentage is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fruitVegetableLegumePercentage),
                "Percentage must be between 0 and 100.");
        }
    }
}
