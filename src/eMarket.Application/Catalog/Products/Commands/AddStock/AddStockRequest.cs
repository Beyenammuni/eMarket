namespace eMarket.Application.Catalog.Products.Commands.AddStock;

public sealed record StockRequest(Guid BranchId, int Quantity);
