
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Common.Interfaces;

public interface IReportsDbContext
{
    DbSet<Order> Orders { get; }

    DbSet<Payment> Payments { get; }
    DbSet<PlatformRevenueLedgerEntry> PlatformRevenueLedgerEntries { get; }

    DbSet<Product> Products { get; }
    DbSet<Branch> Branches { get; }
    DbSet<BranchInventory> BranchInventories { get; }

}
