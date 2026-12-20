namespace eMarket.Application.Admin.Queries.GetPendingBusinesses;

public sealed record GetPendingBusinessesResponse(
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyList<PendingBusinessListItem> Items);

public sealed record PendingBusinessListItem(
    Guid Id,
    string Name,
    int TypeId,
    string TypeName,
    DateTime CreatedAt,
    bool IsApproved);
