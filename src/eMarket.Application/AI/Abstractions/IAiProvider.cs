
namespace eMarket.Application.AI.Abstractions;

public interface IAiProvider
{
    Task<AiCompletionResult> GenerateAsync(
        AiCompletionRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record AiCompletionRequest(
    string SystemInstruction,
    string UserMessage);

public sealed record AiCompletionResult(
    string Content,
    string Provider,
    string Model);
