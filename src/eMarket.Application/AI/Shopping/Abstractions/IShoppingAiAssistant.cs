
namespace eMarket.Application.AI.Shopping.Abstractions;

public interface IShoppingAiAssistant
{
    Task<ShoppingAiAssistantResult> AskAsync(
        ShoppingAiAssistantRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record ShoppingAiAssistantRequest(
    string Message);

public sealed record ShoppingAiAssistantResult(
    string Answer,
    string Provider,
    string Model);
