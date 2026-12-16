
using eMarket.Application.AI.Abstractions;
using Microsoft.Extensions.Options;

namespace eMarket.Infrastructure.AI;

public sealed class AiProviderFactory(
    OpenAiProvider openAiProvider,
    GeminiProvider geminiProvider,
    IOptions<AiProviderOptions> options)
{
    public IAiProvider Create()
    {
        return options.Value.Provider.Trim().ToLowerInvariant() switch
        {
            "openai" => openAiProvider,
            "gemini" => geminiProvider,

            _ => throw new InvalidOperationException(
                $"Unsupported AI provider: {options.Value.Provider}")
        };
    }
}
