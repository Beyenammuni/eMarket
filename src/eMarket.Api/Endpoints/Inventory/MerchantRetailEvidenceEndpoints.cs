using eMarket.Api.Common.Authorization;
using eMarket.Application.AI.Retail;
using eMarket.Application.Common.Constants;

namespace eMarket.Api.Endpoints.Inventory;

public static class MerchantRetailEvidenceEndpoints
{
    public static IEndpointRouteBuilder MapMerchantRetailEvidenceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/seller/ai/retail-evidence/{businessId:guid}")
            .RequireAuthorization()
            .WithTags("Seller AI", "Retail Evidence");

        group.MapPost("/closeouts", async (
            Guid businessId,
            MerchantDailyCloseoutRequest request,
            MerchantRetailEvidenceService service,
            CancellationToken ct) =>
        {
            try
            {
                var id = await service.RecordDailyCloseoutAsync(
                    businessId, request.BranchId, request.BusinessDate,
                    request.TimeZoneId, request.Source, request.IdempotencyKey,
                    request.ClosedAtUtc, request.ReconciliationStatus,
                    request.ExternalReference, ct);
                return Results.Ok(new { Id = id, Accepted = true, Message = "Closeout recorded. Product-level zero-sales observations must still be explicitly supplied." });
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { Error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { Error = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { Error = ex.Message }); }
        }).WithName("RecordMerchantDailyCloseout").RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting);

        group.MapPost("/sales-observations", async (
            Guid businessId,
            MerchantDailySalesObservationRequest request,
            MerchantRetailEvidenceService service,
            CancellationToken ct) =>
        {
            try
            {
                var id = await service.RecordDailySalesObservationAsync(
                    businessId, request.BranchId, request.ProductId, request.VariantId,
                    request.BusinessDate, request.UnitsSold, request.ReturnedUnits,
                    request.CancelledUnits, request.GrossRevenue, request.NetRevenue,
                    request.DiscountAmount, request.Currency, request.IsComplete,
                    request.IsExplicitZeroSales, request.Source, request.SourceRecordKey,
                    request.ObservedAtUtc, request.CloseoutId,
                    cancellationToken: ct);
                return Results.Ok(new { Id = id, Message = "Daily sales observation recorded." });
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { Error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { Error = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { Error = ex.Message }); }
        }).WithName("RecordMerchantDailySalesObservation").RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting);

        group.MapPost("/availability-observations", async (
            Guid businessId,
            MerchantAvailabilityObservationRequest request,
            MerchantRetailEvidenceService service,
            CancellationToken ct) =>
        {
            try
            {
                var id = await service.RecordAvailabilityAsync(
                    businessId, request.BranchId, request.ProductId, request.VariantId,
                    request.CapturedAtUtc, request.OnHandUnits, request.ReservedUnits,
                    request.UnavailableUnits, request.SellableUnits, request.Source, request.SourceRecordKey, ct);
                return Results.Ok(new { Id = id, IsStockout = request.SellableUnits == 0 });
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { Error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { Error = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { Error = ex.Message }); }
        }).WithName("RecordMerchantAvailabilityObservation").RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting);

        group.MapPost("/unfulfilled-demand", async (
            Guid businessId,
            MerchantUnfulfilledDemandRequest request,
            MerchantRetailEvidenceService service,
            CancellationToken ct) =>
        {
            try
            {
                var id = await service.RecordUnfulfilledDemandAsync(
                    businessId, request.BranchId, request.ProductId, request.VariantId,
                    request.OccurredAtUtc, request.RequestedUnits, request.FulfilledUnits,
                    request.UnavailableUnits, request.Reason, request.Source,
                    request.SourceEventKey, ct);
                return Results.Ok(new { Id = id, UnavailableUnits = request.UnavailableUnits, IsEstimatedDemand = false });
            }
            catch (UnauthorizedAccessException) { return Results.Forbid(); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { Error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { Error = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { Error = ex.Message }); }
        }).WithName("RecordMerchantUnfulfilledDemand").RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting);

        return app;
    }
}

public sealed record MerchantDailyCloseoutRequest(
    Guid BranchId, DateOnly BusinessDate, string TimeZoneId, string Source,
    string IdempotencyKey, DateTime ClosedAtUtc,
    string ReconciliationStatus = "Reconciled", string? ExternalReference = null);

public sealed record MerchantDailySalesObservationRequest(
    Guid BranchId, Guid ProductId, Guid? VariantId, DateOnly BusinessDate,
    int UnitsSold, int ReturnedUnits, int CancelledUnits,
    decimal GrossRevenue, decimal NetRevenue, decimal DiscountAmount,
    string Currency, bool IsComplete, bool IsExplicitZeroSales,
    string Source, string SourceRecordKey, DateTime ObservedAtUtc,
    Guid? CloseoutId = null);

public sealed record MerchantAvailabilityObservationRequest(
    Guid BranchId, Guid ProductId, Guid? VariantId, DateTime CapturedAtUtc,
    int OnHandUnits, int ReservedUnits, int UnavailableUnits, int SellableUnits,
    string Source, string SourceRecordKey);

public sealed record MerchantUnfulfilledDemandRequest(
    Guid BranchId, Guid ProductId, Guid? VariantId, DateTime OccurredAtUtc,
    int RequestedUnits, int FulfilledUnits, int UnavailableUnits,
    string Reason, string Source, string SourceEventKey);
