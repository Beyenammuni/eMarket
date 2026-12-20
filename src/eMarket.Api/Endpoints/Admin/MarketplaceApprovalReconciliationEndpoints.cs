using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Payments;
using eMarket.SharedKernel.Constants;
using eMarket.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class MarketplaceApprovalReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapMarketplaceApprovalReconciliationEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/marketplace-approvals")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.SuperAdmin))
            .WithTags("Admin Marketplace Approvals");

        group.MapGet("/", async (
            string? status,
            int? take,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            var query = db.MarketplaceItemApprovals.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!Enum.TryParse<MarketplaceItemApprovalStatus>(status, true, out var parsed) ||
                    !Enum.IsDefined(parsed))
                    return Results.BadRequest(new { Error = "Unsupported approval status." });

                query = query.Where(x => x.Status == parsed);
            }

            var counts = await db.MarketplaceItemApprovals.AsNoTracking()
                .GroupBy(x => x.Status)
                .Select(grouping => new { Status = grouping.Key, Count = grouping.Count() })
                .ToListAsync(ct);

            var approvals = await query
                .OrderBy(x => x.CreatedAtUtc)
                .Take(Math.Clamp(take ?? 100, 1, 500))
                .ToListAsync(ct);

            var rows = approvals.Select(x => new MarketplaceApprovalListItem(
                x.Id,
                x.PaymentId.Value,
                x.ItemId,
                x.PaymentTransactionId,
                x.ConversationId,
                x.Status.ToString(),
                x.AttemptCount,
                x.LastError,
                x.CreatedAtUtc,
                x.UpdatedAtUtc,
                x.CompletedAtUtc,
                x.ReconciledAtUtc,
                x.ReconciledByUserId,
                x.ReconciliationReference,
                x.ReconciliationNote)).ToList();

            return Results.Ok(new
            {
                Items = rows,
                Counts = counts.ToDictionary(x => x.Status.ToString(), x => x.Count)
            });
        })
        .WithName("GetMarketplaceApprovalQueue");

        group.MapPost("/{id:guid}/reconcile", async Task<IResult> (
            Guid id,
            ReconcileMarketplaceApprovalRequest request,
            ICurrentUser currentUser,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (currentUser.UserId is null)
                return Results.Unauthorized();

            if (!request.ProviderEvidenceConfirmed ||
                string.IsNullOrWhiteSpace(request.ProviderReference) ||
                string.IsNullOrWhiteSpace(request.Note))
                return Results.BadRequest(new
                {
                    Error = "Explicit provider evidence confirmation, provider reference and reconciliation note are required."
                });

            var approval = await db.MarketplaceItemApprovals
                .FirstOrDefaultAsync(x => x.Id == id, ct);
            if (approval is null)
                return Results.NotFound();

            try
            {
                approval.ResolveUnknownFromProviderEvidence(
                    request.ProviderConfirmedApproved,
                    request.ProviderReference,
                    request.Note,
                    currentUser.UserId.Value,
                    DateTime.UtcNow);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (ConcurrencyException)
            {
                return Results.Conflict(new { Error = "This approval was reconciled by another administrator. Refresh the queue." });
            }

            return Results.Ok(new
            {
                approval.Id,
                Status = approval.Status.ToString(),
                approval.ReconciledAtUtc,
                approval.ReconciledByUserId,
                approval.ReconciliationReference,
                approval.ReconciliationNote
            });
        })
        .WithName("ReconcileUnknownMarketplaceApproval");

        return app;
    }
}

public sealed record ReconcileMarketplaceApprovalRequest(
    bool ProviderEvidenceConfirmed,
    bool ProviderConfirmedApproved,
    string ProviderReference,
    string Note);

public sealed record MarketplaceApprovalListItem(
    Guid Id,
    Guid PaymentId,
    string ItemId,
    string PaymentTransactionId,
    string ConversationId,
    string Status,
    int AttemptCount,
    string? LastError,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? CompletedAtUtc,
    DateTime? ReconciledAtUtc,
    Guid? ReconciledByUserId,
    string? ReconciliationReference,
    string? ReconciliationNote);
