using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using eMarket.Application.AI.Abstractions;
using Microsoft.Extensions.Options;

namespace eMarket.Infrastructure.AI;

public sealed class OpenAiProvider(
    HttpClient httpClient,
    IOptions<OpenAiOptions> options)
    : IAiProvider
{
    private readonly OpenAiOptions _options = options.Value;

    public async Task<AiCompletionResult> GenerateAsync(
        AiCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException(
                "OpenAI API key is not configured.");
        }

        if (string.IsNullOrWhiteSpace(request.UserMessage))
        {
            throw new ArgumentException(
                "User message cannot be empty.",
                nameof(request));
        }

        var payload = new
        {
            model = _options.Model,
            instructions = request.SystemInstruction,
            input = request.UserMessage
        };

        var json = JsonSerializer.Serialize(payload);

        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            "responses");

        httpRequest.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _options.ApiKey);

        httpRequest.Content = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await httpClient.SendAsync(
            httpRequest,
            cancellationToken);

        var responseContent = await response.Content.ReadAsStringAsync(
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"OpenAI request failed with status " +
                $"{(int)response.StatusCode}.",
                null,
                response.StatusCode);
        }

        using var document = JsonDocument.Parse(responseContent);

        var outputText = ExtractOutputText(document.RootElement);

        if (string.IsNullOrWhiteSpace(outputText))
        {
            throw new InvalidOperationException(
                "OpenAI returned an empty response.");
        }

        return new AiCompletionResult(
            Content: outputText,
            Provider: "OpenAI",
            Model: _options.Model);
    }

    private static string ExtractOutputText(
        JsonElement root)
    {
        if (!root.TryGetProperty("output", out var output))
        {
            return string.Empty;
        }

        var result = new StringBuilder();

        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out var content))
                continue;

            foreach (var part in content.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var text) &&
                    text.ValueKind == JsonValueKind.String)
                {
                    result.Append(text.GetString());
                }
            }
        }

        return result.ToString();
    }
}
