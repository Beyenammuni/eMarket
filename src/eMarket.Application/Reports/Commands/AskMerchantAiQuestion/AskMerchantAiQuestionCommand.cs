using eMarket.Application.AI.Merchant;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Reports.Commands.AskMerchantAiQuestion;

public sealed record AskMerchantAiQuestionCommand(
    Guid BusinessId,
    Guid? BranchId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string Question)
    : IRequest<Result<MerchantAiChatResponse>>;
