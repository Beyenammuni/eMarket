namespace eMarket.Infrastructure.AI;

public sealed class OpenAiOptions
{
    public const string SectionName = "AI:OpenAI";

    public string ApiKey { get; init; } = string.Empty;

    public string Model { get; init; } = "gpt-5.5";

    public string BaseUrl { get; init; } = "https://api.openai.com/v1/";

    public int TimeoutSeconds { get; init; } = 60;
}
