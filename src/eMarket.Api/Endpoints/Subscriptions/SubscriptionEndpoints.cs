using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Subscriptions.Commands.CancelSubscription;
using eMarket.Application.Subscriptions.Commands.CreateSubscription;
using eMarket.Application.Subscriptions.Commands.GenerateSubscriptionOrder;
using eMarket.Application.Subscriptions.Commands.ManageBusinessSubscription;
using eMarket.Application.Subscriptions.Commands.SkipSubscription;
using eMarket.Application.Subscriptions.Commands.UpdateSubscription;
using eMarket.Application.Subscriptions.Queries.GetBusinessSubscriptions;
using eMarket.Application.Subscriptions.Queries.GetMySubscription;
using eMarket.SharedKernel.Constants;
using MediatR;

namespace eMarket.Api.Endpoints.Subscriptions;

public static class SubscriptionEndpoints
{
    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/subscriptions").WithTags("Subscriptions");
        group.MapPost("", Create).RequireRoles(Roles.Customer);
        group.MapGet("", GetAll).RequireRoles(Roles.Customer);
        group.MapGet("/{id:guid}", Get).RequireRoles(Roles.Customer);
        group.MapPut("/{id:guid}", Update).RequireRoles(Roles.Customer);
        group.MapPost("/{id:guid}/skip", Skip).RequireRoles(Roles.Customer);
        group.MapPost("/{id:guid}/cancel", Cancel).RequireRoles(Roles.Customer);
        group.MapPost("/{id:guid}/generate-order", GenerateOrder).RequireRoles(Roles.Admin, Roles.SuperAdmin);
        group.MapPost(
            "/business/{businessId:guid}/{subscriptionId:guid}/skip",
            SkipBusinessSubscription)
            .RequireBusinessPermission(Permissions.Subscriptions.Skip)
            .RequireSellerPlanFeature(SellerPlanFeatureCodes.Subscriptions.Management);

        group.MapPost(
            "/business/{businessId:guid}/{subscriptionId:guid}/cancel",
            CancelBusinessSubscription)
            .RequireBusinessPermission(Permissions.Subscriptions.Cancel)
            .RequireSellerPlanFeature(SellerPlanFeatureCodes.Subscriptions.Management);

        group.MapGet(
    "/business/{businessId:guid}",
    GetBusinessSubscriptions)
    .RequireBusinessPermission(
        Permissions.Subscriptions.View)
    .RequireSellerPlanFeature(SellerPlanFeatureCodes.Subscriptions.Management);
        return app;
    }
    static async Task<IResult> Create(CreateSubscriptionCommand command, ISender sender, CancellationToken ct) => ToResult(await sender.Send(command, ct));
    static async Task<IResult> SkipBusinessSubscription(
        Guid businessId,
        Guid subscriptionId,
        ISender sender,
        CancellationToken ct)
    {
        return ToResult(await sender.Send(
            new SkipBusinessSubscriptionCommand(businessId, subscriptionId), ct));
    }

    static async Task<IResult> CancelBusinessSubscription(
        Guid businessId,
        Guid subscriptionId,
        ISender sender,
        CancellationToken ct)
    {
        return ToResult(await sender.Send(
            new CancelBusinessSubscriptionCommand(businessId, subscriptionId), ct));
    }

    static async Task<IResult> GetBusinessSubscriptions(
    Guid businessId,
    ISender sender,
    CancellationToken ct)
    {
        return ToResult(
            await sender.Send(
                new GetBusinessSubscriptionsQuery(
                    businessId),
                ct));
    }
    static async Task<IResult> GetAll(ISender sender, CancellationToken ct) => ToResult(await sender.Send(new GetMySubscriptionsQuery(), ct));
    static async Task<IResult> Get(Guid id, ISender sender, CancellationToken ct) => ToResult(await sender.Send(new GetMySubscriptionQuery(id), ct));
    static async Task<IResult> Update(Guid id, UpdateSubscriptionCommand command, ISender sender, CancellationToken ct) => ToResult(await sender.Send(command with { SubscriptionId = id }, ct));
    static async Task<IResult> Skip(Guid id, ISender sender, CancellationToken ct) => ToResult(await sender.Send(new SkipSubscriptionCommand(id), ct));
    static async Task<IResult> Cancel(Guid id, ISender sender, CancellationToken ct) => ToResult(await sender.Send(new CancelSubscriptionCommand(id), ct));
    static async Task<IResult> GenerateOrder(Guid id, ISender sender, CancellationToken ct) => ToResult(await sender.Send(new GenerateSubscriptionOrderCommand(id), ct));
    static IResult ToResult(eMarket.SharedKernel.Results.Result r) => r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok();
    static IResult ToResult<T>(eMarket.SharedKernel.Results.Result<T> r) => r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value);
}
