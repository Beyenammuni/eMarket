using eMarket.Domain.Businesses;
using eMarket.Domain.AI.Retail;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Procurement;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Common.Interfaces;

public interface IBusinessDbContext
{
    DbSet<Business> Businesses { get; }
    DbSet<MerchantDailyCloseout> MerchantDailyCloseouts { get; }
    DbSet<MerchantDailySalesObservation> MerchantDailySalesObservations { get; }
    DbSet<MerchantInventoryAvailabilityObservation> MerchantInventoryAvailabilityObservations { get; }
    DbSet<MerchantUnfulfilledDemandEvent> MerchantUnfulfilledDemandEvents { get; }

    DbSet<BusinessMember> BusinessMembers { get; }
    DbSet<Branch> Branches { get; }
    DbSet<BusinessMemberPermission> BusinessMemberPermissions { get; }
    DbSet<BranchInventory> BranchInventories { get; }
    DbSet<InventoryLot> InventoryLots { get; }
    DbSet<InventoryWriteOff> InventoryWriteOffs { get; }
    DbSet<OrderLotAllocation> OrderLotAllocations { get; }
    DbSet<Product> Products { get; }
    DbSet<ProducerSupplyOffer> ProducerSupplyOffers { get; }
    DbSet<ProducerSupplyOfferBranchCoverage> ProducerSupplyOfferBranchCoverages { get; }
    DbSet<SupplierPurchaseOrder> SupplierPurchaseOrders { get; }
    DbSet<SupplierPurchaseOrderReceipt> SupplierPurchaseOrderReceipts { get; }
    DbSet<SupplierPurchaseOrderEtaRevision> SupplierPurchaseOrderEtaRevisions { get; }
    DbSet<B2BCommissionPolicy> B2BCommissionPolicies { get; }
    DbSet<PlatformRevenueLedgerEntry> PlatformRevenueLedgerEntries { get; }
    DbSet<IyzicoSettlementBatch> IyzicoSettlementBatches { get; }
    DbSet<IyzicoSettlementLine> IyzicoSettlementLines { get; }

    DbSet<Order> Orders { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PaymentRefund> PaymentRefunds { get; }
    DbSet<MarketplaceItemApproval> MarketplaceItemApprovals { get; }

    DbSet<BusinessActivityLog> BusinessActivityLogs { get; }

    Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default);
    DbSet<SellerPlan> SellerPlans { get; }
    DbSet<SellerPlanSubscription> SellerPlanSubscriptions { get; }
    DbSet<SellerPlanPayment> SellerPlanPayments { get; }
    DbSet<SellerPlanRefund> SellerPlanRefunds { get; }
    DbSet<SellerPlanFeature> SellerPlanFeatures { get; }
    Task ExecuteInSerializableTransactionAsync(
    Func<CancellationToken, Task> operation,
    CancellationToken cancellationToken = default);
}
