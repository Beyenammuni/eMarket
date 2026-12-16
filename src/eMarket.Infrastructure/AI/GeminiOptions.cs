
namespace eMarket.Infrastructure.AI;

public sealed class GeminiOptions
{
    public const string SectionName = "AI:Gemini";

    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = "gemini-3.5-flash-lite";

    public int TimeoutSeconds { get; init; } = 60;
}
