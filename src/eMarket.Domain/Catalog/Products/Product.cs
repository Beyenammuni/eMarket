using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products.Events;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Catalog.Products.Options;
using eMarket.Domain.Catalog.Products.Rules;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.SharedKernel.Common;
using eMarket.SharedKernel.Results;

namespace eMarket.Domain.Catalog.Products;

public sealed class Product : AggregateRoot<ProductId>
{
    private Product()
    {
    }
    private Product(
        ProductId id,
        BusinessId businessId,
        CategoryId categoryId,
        ProductName name,
        ProductDescription description,
        Money price,
        Sku sku,
        string? imageUrl= null)
    {
        Id = id;
        BusinessId = businessId;
        CategoryId = categoryId;
        Name = name;
        Description = description;
        Price = price;
        Sku = sku;
        ImageUrl = imageUrl;

        Status = ProductStatus.Draft;
        StockQuantity = 0;
        CreatedAt = DateTime.UtcNow;
    }

    public BusinessId BusinessId { get; private set; } = default!;

    public CategoryId CategoryId { get; private set; } = default!;

    public ProductName Name { get; private set; } = default!;

    public ProductDescription Description { get; private set; } = default!;

    public Money Price { get; private set; } = default!;

    public Sku Sku { get; private set; } = default!;

    public string? ImageUrl { get; private set; }

    public ProductStatus Status { get; private set; }

    public int StockQuantity { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public bool IsDeleted { get; private set; }

    private readonly List<ProductImage> _images = [];

    public IReadOnlyCollection<ProductImage> Images => _images.AsReadOnly();

    private readonly List<ProductVariant> _variants = [];

    public IReadOnlyCollection<ProductVariant> Variants
        => _variants.AsReadOnly();
    private readonly List<ProductOptionGroup> _optionGroups = [];
    public ProductNutritionProfile? NutritionProfile { get; private set; }
    public ProductPackage? Package { get; private set; }
    public ICollection<ProductDietaryClassification> DietaryClassifications { get; private set; } = [];
    public AllergenInformationStatus AllergenInformationStatus
    {
        get;
        private set;
    } = AllergenInformationStatus.Unknown;
    public IReadOnlyCollection<ProductOptionGroup> OptionGroups
        => _optionGroups.AsReadOnly();
    public static Result<Product> Create(
        BusinessId businessId,
        CategoryId categoryId,
        ProductName name,
        ProductDescription description,
        Money price,
        Sku sku,
        string? imageUrl = null)
    {
        var product = new Product(
            ProductId.New(),
            businessId,
            categoryId,
            name,
            description,
            price,
            sku,
            imageUrl);

        product.AddDomainEvent(
            new ProductCreatedDomainEvent(product.Id));

        return Result<Product>.Success(product);
    }

    public Result Rename(ProductName newName)
    {
        if (Name == newName)
        {
            return Result.Failure(ProductErrors.SameName);
        }

        Name = newName;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductRenamedDomainEvent(Id, newName));

        return Result.Success();
    }
    public Result Delete()
    {
        if (IsDeleted)
            return Result.Failure(
                ProductErrors.AlreadyDeleted);

        IsDeleted = true;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result ChangePrice(Money newPrice)
    {
        if (new ProductCannotHaveSamePriceRule(Price, newPrice).IsBroken())
        {
            return Result.Failure(ProductErrors.SamePrice);
        }

        if (new ProductPriceMustBePositiveRule(newPrice).IsBroken())
        {
            return Result.Failure(ProductErrors.ProductPriceMustBePositive);
        }

        Price = newPrice;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductPriceChangedDomainEvent(Id, newPrice));

        return Result.Success();
    }

    public Result IncreaseStock(int quantity)
    {
        if (quantity <= 0)
        {
            return Result.Failure(ProductErrors.InvalidStock);
        }

        StockQuantity += quantity;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductStockIncreasedDomainEvent(Id, quantity));

        return Result.Success();
    }

    public Result DecreaseStock(int quantity)
    {
        if (quantity <= 0)
        {
            return Result.Failure(ProductErrors.InvalidStock);
        }

        if (StockQuantity < quantity)
        {
            return Result.Failure(ProductErrors.InvalidStock);
        }

        StockQuantity -= quantity;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductStockDecreasedDomainEvent(Id, quantity));

        return Result.Success();
    }

    public Result ChangeImage(string? imageUrl)
    {
        ImageUrl = imageUrl;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }

    public Result SetImages(IEnumerable<string>? imageUrls)
    {
        var urls = (imageUrls ?? Array.Empty<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (urls.Count > 10)
        {
            return Result.Failure(new Error(
                "Product.TooManyImages",
                "A product can have at most 10 gallery images."));
        }

        if (urls.Any(url =>
            url.Length > 2048 ||
            !Uri.TryCreate(url, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp)))
        {
            return Result.Failure(new Error(
                "Product.InvalidImageUrl",
                "Every product image must be a valid HTTP or HTTPS URL."));
        }

        _images.Clear();
        for (var index = 0; index < urls.Count; index++)
        {
            _images.Add(ProductImage.Create(
                Id,
                urls[index],
                Name.Value,
                index,
                index == 0));
        }

        ImageUrl = urls.FirstOrDefault();
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }

    public Result Activate()
    {
        if (Status == ProductStatus.Active)
        {
            return Result.Failure(ProductErrors.AlreadyActive);
        }

        Status = ProductStatus.Active;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductActivatedDomainEvent(Id));

        return Result.Success();
    }

    public Result Deactivate()
    {
        if (Status == ProductStatus.Inactive)
        {
            return Result.Failure(ProductErrors.AlreadyInactive);
        }

        Status = ProductStatus.Inactive;
        UpdatedAt = DateTime.UtcNow;

        AddDomainEvent(
            new ProductDeactivatedDomainEvent(Id));

        return Result.Success();
    }

    public Result ChangeDescription(
    ProductDescription newDescription)
    {
        Description = newDescription;

        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result ChangeCategory(
       CategoryId newCategoryId)
    {
        if (CategoryId == newCategoryId)
        {
            return Result.Success();
        }

        CategoryId = newCategoryId;

        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result ChangeSku(Sku newSku)
    {
        if (Sku == newSku)
        {
            return Result.Success();
        }

        Sku = newSku;

        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result AddVariant(ProductVariant variant)
    {
        ArgumentNullException.ThrowIfNull(variant);

        if (variant.ProductId != Id)
        {
            throw new ArgumentException(
                "The variant belongs to a different product.",
                nameof(variant));
        }

        if (_variants.Any(x => x.Id == variant.Id))
        {
            return Result.Failure(
                ProductErrors.VariantAlreadyExists);
        }

        _variants.Add(variant);
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result AddOptionGroup(ProductOptionGroup optionGroup)
    {
        ArgumentNullException.ThrowIfNull(optionGroup);

        if (optionGroup.ProductId != Id)
        {
            throw new ArgumentException(
                "The option group belongs to a different product.",
                nameof(optionGroup));
        }

        if (_optionGroups.Any(x => x.Id == optionGroup.Id))
        {
            return Result.Failure(
                ProductErrors.OptionGroupAlreadyExists);
        }

        _optionGroups.Add(optionGroup);
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result SetNutritionProfile(
    ProductNutritionProfile nutritionProfile)
    {
        ArgumentNullException.ThrowIfNull(nutritionProfile);

        if (nutritionProfile.ProductId != Id)
        {
            return Result.Failure(
                ProductErrors.InvalidNutritionProfile);
        }

        NutritionProfile = nutritionProfile;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    private readonly List<ProductAllergen> _allergens = [];

    public IReadOnlyCollection<ProductAllergen> Allergens
        => _allergens.AsReadOnly();
    public Result AddAllergen(ProductAllergen allergen)
    {
        ArgumentNullException.ThrowIfNull(allergen);

        if (allergen.ProductId != Id)
        {
            return Result.Failure(
                ProductErrors.InvalidAllergen);
        }

        if (_allergens.Any(x => x.Allergen == allergen.Allergen))
        {
            return Result.Failure(
                ProductErrors.AllergenAlreadyExists);
        }

        _allergens.Add(allergen);
        AllergenInformationStatus = AllergenInformationStatus.Incomplete;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result RemoveAllergen(AllergenType allergen)
    {
        var existing = _allergens.FirstOrDefault(
            x => x.Allergen == allergen);

        if (existing is null)
        {
            return Result.Failure(
                ProductErrors.AllergenNotFound);
        }

        _allergens.Remove(existing);
        AllergenInformationStatus = AllergenInformationStatus.Incomplete;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public Result UpdateAllergenInformationStatus(
    AllergenInformationStatus status)
    {
        if (!Enum.IsDefined(status))
        {
            return Result.Failure(
                ProductErrors.InvalidAllergenInformationStatus);
        }

        if (status == AllergenInformationStatus.NoKnownAllergens &&
            _allergens.Count > 0)
        {
            return Result.Failure(
                ProductErrors.AllergensExist);
        }

        if (status == AllergenInformationStatus.Complete &&
            _allergens.Count == 0)
        {
            return Result.Failure(
                ProductErrors.AllergenAssessmentRequired);
        }

        if (status == AllergenInformationStatus.Unknown &&
            _allergens.Count > 0)
        {
            return Result.Failure(
                ProductErrors.AllergensExist);
        }

        AllergenInformationStatus = status;
        UpdatedAt = DateTime.UtcNow;

        return Result.Success();
    }
    public void AddDietaryClassification(
    ProductDietaryClassification classification)
    {
        ArgumentNullException.ThrowIfNull(classification);

        UpdateDietaryClassifications([classification]);
    }
    public void UpdateDietaryClassifications(
     IEnumerable<ProductDietaryClassification> classifications)
    {
        ArgumentNullException.ThrowIfNull(classifications);

        var items = classifications.ToList();

        if (items.Any(x => x.ProductId != Id))
            throw new InvalidOperationException(
                "Dietary classifications must belong to this product.");

        foreach (var item in items)
        {
            var existing = DietaryClassifications
                .Where(x => x.Type == item.Type)
                .ToList();

            foreach (var classification in existing)
                DietaryClassifications.Remove(classification);

            DietaryClassifications.Add(item);
        }
    }

    public Result SetPackage(ProductPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        Package = package;
        UpdatedAt = DateTime.UtcNow;
        return Result.Success();
    }
}
