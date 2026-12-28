
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.AI.Nutrition.Models;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
   using eMarket.Domain.Catalog.Products.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class ProductRepository : IProductRepository
{
    private readonly AppDbContext _context;

    public ProductRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Product product,
        CancellationToken cancellationToken = default)
    {
        await _context.Products.AddAsync(
            product,
            cancellationToken);
    }

    public async Task<Product?> GetByIdAsync(
        ProductId id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsSplitQuery()
            .Include(x => x.Variants)
            .Include(x => x.Images)
            .Include(x => x.OptionGroups)
                .ThenInclude(x => x.Options)
            .Include(x => x.NutritionProfile)
            .Include(x => x.Allergens)
            .Include(x => x.DietaryClassifications)
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<Product?> GetByIdAsync(
        ProductId id,
        BusinessId businessId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsSplitQuery()
            .Include(x => x.Variants)
            .Include(x => x.Images)
            .Include(x => x.OptionGroups)
                .ThenInclude(x => x.Options)
            .Include(x => x.NutritionProfile)
            .Include(x => x.Allergens)
            .Include(x => x.DietaryClassifications)
            .FirstOrDefaultAsync(
                x => x.Id == id &&
                     x.BusinessId == businessId,
                cancellationToken);
    }

    public async Task<bool> ExistsAsync(
        BusinessId businessId,
        ProductName name,
        ProductId? excludedId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Products
            .Where(x =>
                x.BusinessId == businessId &&
                x.Name == name);

        if (excludedId is not null)
        {
            query = query.Where(
                x => x.Id != excludedId);
        }

        return await query.AnyAsync(
            cancellationToken);
    }

    public async Task<List<Product>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<(List<Product> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        BusinessId? businessId,
        CategoryId? categoryId,
        string? sortBy,
        bool sortDescending,
        CancellationToken cancellationToken = default,
        bool activeOnly = false,
        bool inStockOnly = false,
        Guid? branchId = null)
    {
        var query = _context.Products
            .AsNoTracking()
            .Include(x => x.Variants)
            .Where(x => !x.IsDeleted)
            .AsQueryable();

        if (activeOnly)
        {
            query = query.Where(x => x.Status == ProductStatus.Active);
        }

        if (inStockOnly)
        {
            var availableInventory = _context.BranchInventories
                .AsNoTracking()
                .Where(inventory =>
                    inventory.Quantity > inventory.ReservedQuantity &&
                    _context.Branches.Any(branch =>
                        branch.Id == inventory.BranchId && branch.IsActive));

            if (branchId.HasValue)
            {
                var selectedBranchId = eMarket.Domain.Businesses.BranchId.Create(branchId.Value);
                availableInventory = availableInventory.Where(
                    inventory => inventory.BranchId == selectedBranchId);
            }

            query = query.Where(product =>
                product.Variants.Any(variant =>
                    variant.IsActive &&
                    availableInventory.Any(inventory =>
                        inventory.ProductId == product.Id &&
                        inventory.VariantId == variant.Id)) ||
                (!product.Variants.Any(variant => variant.IsActive) &&
                    availableInventory.Any(inventory =>
                        inventory.ProductId == product.Id &&
                        inventory.VariantId == null)));
        }

        // Business isolation
        if (businessId is not null)
        {
            query = query.Where(
                x => x.BusinessId == businessId);
        }

        // Category filtering
        if (categoryId is not null)
        {
            query = query.Where(
                x => x.CategoryId == categoryId);
        }

        // SQL-based search using ValueConverters
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();

            query = query.Where(
                x =>
                    ((string)(object)x.Name).Contains(search) ||
                    ((string)(object)x.Sku).Contains(search));
        }

        var totalCount = await query.CountAsync(
            cancellationToken);

        query = sortBy?.Trim().ToLowerInvariant() switch
        {
            "price" => sortDescending
                ? query.OrderByDescending(x => x.Price.Amount)
                : query.OrderBy(x => x.Price.Amount),

            "createdat" => sortDescending
                ? query.OrderByDescending(x => x.CreatedAt)
                : query.OrderBy(x => x.CreatedAt),

            "name" => sortDescending
                ? query.OrderByDescending(x => x.Name)
                : query.OrderBy(x => x.Name),

            _ => sortDescending
                ? query.OrderByDescending(x => x.Id)
                : query.OrderBy(x => x.Id)
        };

        var items = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<IReadOnlyCollection<ProductStockAvailability>> GetStockAvailabilityAsync(
        IReadOnlyCollection<ProductId> productIds,
        Guid? branchId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(productIds);
        var requestedIds = productIds.Distinct().ToArray();
        if (requestedIds.Length == 0)
            return [];

        var activeBranches = _context.Branches
            .AsNoTracking()
            .Where(branch => branch.IsActive);

        if (branchId.HasValue)
        {
            var selectedBranchId = eMarket.Domain.Businesses.BranchId.Create(branchId.Value);
            activeBranches = activeBranches.Where(branch => branch.Id == selectedBranchId);
        }

        var activeBranchIds = await activeBranches
            .Select(branch => branch.Id)
            .ToListAsync(cancellationToken);

        if (activeBranchIds.Count == 0)
            return [];

        var groupedStock = await _context.BranchInventories
            .AsNoTracking()
            .Where(inventory =>
                requestedIds.Contains(inventory.ProductId) &&
                activeBranchIds.Contains(inventory.BranchId))
            .GroupBy(inventory => new
            {
                inventory.ProductId,
                inventory.VariantId
            })
            .Select(group => new
            {
                group.Key.ProductId,
                group.Key.VariantId,
                AvailableQuantity = group.Sum(inventory =>
                    inventory.Quantity - inventory.ReservedQuantity)
            })
            .ToListAsync(cancellationToken);

        return groupedStock
            .Select(item => new ProductStockAvailability(
                item.ProductId.Value,
                item.VariantId,
                item.AvailableQuantity))
            .ToArray();
    }

    public async Task<List<Product>> GetByIdsAsync(
        IReadOnlyCollection<ProductId> ids,
        BusinessId businessId,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
            return [];

        return await _context.Products
            .Where(x =>
                ids.Contains(x.Id) &&
                x.BusinessId == businessId)
            .ToListAsync(cancellationToken);
    }

    public async Task<(List<Product> Items, int TotalCount)>
        SearchNutritionProductsAsync(
            NutritionProductSearchCriteria criteria,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var page = Math.Max(criteria.Page, 1);
        var pageSize = Math.Clamp(criteria.PageSize, 1, 100);

        var query = _context.Products
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.NutritionProfile)
            .Include(x => x.Allergens)
            .Include(x => x.DietaryClassifications)
            .Where(x =>
                !x.IsDeleted &&
                x.Status == ProductStatus.Active);

        if (criteria.InStockOnly)
        {
            query = query.Where(product =>
                _context.BranchInventories.Any(inventory =>
                    inventory.ProductId == product.Id &&
                    inventory.VariantId == null &&
                    inventory.Quantity > inventory.ReservedQuantity &&
                    _context.Branches.Any(branch =>
                        branch.Id == inventory.BranchId && branch.IsActive)));
        }

        if (!string.IsNullOrWhiteSpace(criteria.SearchTerm))
        {
            var searchTerm = criteria.SearchTerm.Trim();

            query = query.Where(
                x =>
                    ((string)(object)x.Name).Contains(searchTerm) ||
                    ((string)(object)x.Sku).Contains(searchTerm));
        }

        if (criteria.Category is not null)
        {
            query = query.Where(
                x => x.NutritionProfile != null &&
                     x.NutritionProfile.ProductCategory == criteria.Category.Value);
        }
        if (criteria.MeasurementBasis is not null)
        {
            query = query.Where(x =>
                x.NutritionProfile != null &&
                x.NutritionProfile.MeasurementBasis ==
                    criteria.MeasurementBasis.Value);
        }
        if (criteria.VerifiedOnly)
        {
            query = query.Where(x =>
                x.NutritionProfile != null &&
                x.NutritionProfile.IsVerified);
        }
        if (criteria.MinProtein is not null)
        {
            query = query.Where(
                x => x.NutritionProfile != null &&
                     x.NutritionProfile.Protein >= criteria.MinProtein.Value);
        }
        if (criteria.MaxSugar is not null)
        {
            query = query.Where(
                x => x.NutritionProfile != null &&
                     x.NutritionProfile.Sugars <= criteria.MaxSugar.Value);
        }

        if (criteria.MaxSalt is not null)
        {
            query = query.Where(
                x => x.NutritionProfile != null &&
                     x.NutritionProfile.Salt <= criteria.MaxSalt.Value);
        }

        var totalCount = await query.CountAsync(
            cancellationToken);

        var orderedQuery = criteria.RankingPreference switch
        {
            NutritionRankingPreference.HighestProtein => query
                .OrderByDescending(x => x.NutritionProfile!.Protein.HasValue)
                .ThenByDescending(x => x.NutritionProfile!.Protein)
                .ThenBy(x => x.Price.Amount),

            NutritionRankingPreference.LowestSugar => query
                .OrderByDescending(x => x.NutritionProfile!.Sugars.HasValue)
                .ThenBy(x => x.NutritionProfile!.Sugars)
                .ThenBy(x => x.Price.Amount),

            NutritionRankingPreference.LowestSalt => query
                .OrderByDescending(x => x.NutritionProfile!.Salt.HasValue)
                .ThenBy(x => x.NutritionProfile!.Salt)
                .ThenBy(x => x.Price.Amount),

            NutritionRankingPreference.LowestEnergy => query
                .OrderByDescending(x => x.NutritionProfile!.EnergyKcal.HasValue)
                .ThenBy(x => x.NutritionProfile!.EnergyKcal)
                .ThenBy(x => x.Price.Amount),

            _ => query.OrderBy(x => x.Price.Amount)
        };

        var items = await orderedQuery
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(List<Product> Items, int TotalCount)>
        SearchShoppingProductsAsync(
            ShoppingProductSearchCriteria criteria,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var page = Math.Max(criteria.Page, 1);
        var pageSize = Math.Clamp(criteria.PageSize, 1, 100);

        if ((criteria.MinPrice.HasValue || criteria.MaxPrice.HasValue) &&
            !criteria.Currency.HasValue)
        {
            throw new ArgumentException(
                "Currency is required when filtering by price.",
                nameof(criteria));
        }

        if (criteria.MinPrice < 0 || criteria.MaxPrice < 0)
        {
            throw new ArgumentException(
                "Price filters cannot be negative.",
                nameof(criteria));
        }

        if (criteria.MinPrice.HasValue &&
            criteria.MaxPrice.HasValue &&
            criteria.MinPrice > criteria.MaxPrice)
        {
            throw new ArgumentException(
                "Minimum price cannot exceed maximum price.",
                nameof(criteria));
        }

        var query = _context.Products
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.NutritionProfile)
            .Include(x => x.Allergens)
            .Include(x => x.DietaryClassifications)
            .Where(x =>
                !x.IsDeleted &&
                x.Status == ProductStatus.Active);

        if (criteria.InStockOnly)
        {
            query = query.Where(product =>
                _context.BranchInventories.Any(inventory =>
                    inventory.ProductId == product.Id &&
                    inventory.VariantId == null &&
                    inventory.Quantity > inventory.ReservedQuantity &&
                    _context.Branches.Any(branch =>
                        branch.Id == inventory.BranchId && branch.IsActive)));
        }
        if (criteria.BusinessId is not null)
        {
            query = query.Where(
                x => x.BusinessId == criteria.BusinessId);
        }

        if (criteria.CategoryId is not null)
        {
            query = query.Where(
                x => x.CategoryId == criteria.CategoryId);
        }

        if (!string.IsNullOrWhiteSpace(criteria.SearchTerm))
        {
            var searchTerm = criteria.SearchTerm.Trim();

            query = query.Where(x =>
                ((string)(object)x.Name).Contains(searchTerm) ||
                ((string)(object)x.Sku).Contains(searchTerm));
        }

        if (criteria.Currency.HasValue)
        {
            query = query.Where(
                x => x.Price.Currency == criteria.Currency.Value);
        }

        if (criteria.MinPrice.HasValue)
        {
            query = query.Where(
                x => x.Price.Amount >= criteria.MinPrice.Value);
        }

        if (criteria.MaxPrice.HasValue)
        {
            query = query.Where(
                x => x.Price.Amount <= criteria.MaxPrice.Value);
        }

        var totalCount = await query.CountAsync(
            cancellationToken);

        var sortBy = criteria.SortBy?.Trim().ToLowerInvariant();

        var orderedQuery = sortBy switch
        {
            "price" when criteria.Currency.HasValue =>
                criteria.SortDescending
                    ? query.OrderByDescending(x => x.Price.Amount)
                    : query.OrderBy(x => x.Price.Amount),

            "stock" =>
                criteria.SortDescending
                    ? query.OrderByDescending(x => _context.BranchInventories
                        .Where(inventory => inventory.ProductId == x.Id &&
                            inventory.VariantId == null &&
                            _context.Branches.Any(branch => branch.Id == inventory.BranchId && branch.IsActive))
                        .Sum(inventory => (int?)(inventory.Quantity - inventory.ReservedQuantity)) ?? 0)
                    : query.OrderBy(x => _context.BranchInventories
                        .Where(inventory => inventory.ProductId == x.Id &&
                            inventory.VariantId == null &&
                            _context.Branches.Any(branch => branch.Id == inventory.BranchId && branch.IsActive))
                        .Sum(inventory => (int?)(inventory.Quantity - inventory.ReservedQuantity)) ?? 0),

            "createdat" =>
                criteria.SortDescending
                    ? query.OrderByDescending(x => x.CreatedAt)
                    : query.OrderBy(x => x.CreatedAt),

            _ => query.OrderByDescending(x => x.CreatedAt)
        };

        var items = await orderedQuery
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }


}
