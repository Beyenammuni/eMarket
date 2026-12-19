using eMarket.Api.Common;
using eMarket.Application.Reports.Commands.AskMerchantAiQuestion;
using MediatR;

namespace eMarket.Api.Endpoints.Reports;

public static class AskMerchantAiQuestionEndpoint
{
    public static IEndpointRouteBuilder MapAskMerchantAiQuestionEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost(
            "/api/seller/ai/chat",
            async (
                AskMerchantAiQuestionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new AskMerchantAiQuestionCommand(
                        request.BusinessId,
                        request.BranchId,
                        request.FromUtc,
                        request.ToUtc,
                        request.Question),
                    cancellationToken);

                return result.IsFailure
                    ? ApiResults.Failure(result.Error)
                    : Results.Ok(result.Value);
            })
            .RequireAuthorization()
            .RequireRateLimiting("merchant-ai")
            .RequireRateLimiting("auth")
            .WithName("AskMerchantAiQuestion")
            .WithTags("Seller AI");

        return app;
    }
}

public sealed record AskMerchantAiQuestionRequest(
    Guid BusinessId,
    Guid? BranchId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string Question);
