
using eMarket.Application.AI.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace eMarket.Infrastructure.AI;

public sealed class GeminiProvider(
    HttpClient httpClient,
    IOptions<GeminiOptions> options)
    : IAiProvider
{
    private readonly GeminiOptions _options = options.Value;


    public async Task<AiCompletionResult> GenerateAsync(
        AiCompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            throw new InvalidOperationException(
                "Gemini API key is not configured.");
        }

        if (string.IsNullOrWhiteSpace(request.UserMessage))
        {
            throw new ArgumentException(
                "User message cannot be empty.",
                nameof(request));
        }

        var endpoint = $"models/{_options.Model}:generateContent";

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[]
                {
                new { text = request.SystemInstruction }
            }
            },
            contents = new[]
            {
            new
            {
                role = "user",
                parts = new[]
                {
                    new { text = request.UserMessage }
                }
            }
        }
        };

        var json = JsonSerializer.Serialize(payload);

        const int maxAttempts = 3;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var httpRequest = new HttpRequestMessage(
                HttpMethod.Post,
                endpoint);

            httpRequest.Content = new StringContent(
                json,
                Encoding.UTF8,
                "application/json");

            httpRequest.Headers.Add(
                "x-goog-api-key",
                _options.ApiKey);

            using var response = await httpClient.SendAsync(
                httpRequest,
                cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return await ParseResponseAsync(
                    response,
                    cancellationToken);
            }

            var errorBody = await response.Content.ReadAsStringAsync(
                cancellationToken);

            var errorMessage = ExtractErrorMessage(errorBody);

            var exception = new HttpRequestException(
                $"Gemini API error ({(int)response.StatusCode}): {errorMessage}",
                null,
                response.StatusCode);

            if (!IsTransient(response.StatusCode) ||
                attempt == maxAttempts)
            {
                throw exception;
            }

            var delay = TimeSpan.FromSeconds(
                Math.Pow(2, attempt - 1));

            await Task.Delay(delay, cancellationToken);
        }

        throw new InvalidOperationException(
            "Gemini request failed unexpectedly.");
    }

    private static bool IsTransient(HttpStatusCode statusCode)
    {
        return statusCode is
            HttpStatusCode.TooManyRequests or
            HttpStatusCode.InternalServerError or
            HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.GatewayTimeout;
    }

    private static string ExtractErrorMessage(string errorBody)
    {
        try
        {
            using var document = JsonDocument.Parse(errorBody);

            if (document.RootElement.TryGetProperty(
                    "error",
                    out var error) &&
                error.TryGetProperty(
                    "message",
                    out var message))
            {
                return message.GetString()
                    ?? "Unknown Gemini API error.";
            }
        }
        catch (JsonException)
        {
            // Keep the fallback message.
        }

        return "Gemini returned an invalid error response.";
    }

    private async Task<AiCompletionResult> ParseResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var responseContent = await response.Content.ReadAsStringAsync(
            cancellationToken);

        using var document = JsonDocument.Parse(responseContent);

        if (!document.RootElement.TryGetProperty(
                "candidates",
                out var candidates) ||
            candidates.GetArrayLength() == 0)
        {
            throw new InvalidOperationException(
                "Gemini returned no candidates.");
        }

        var content = candidates[0].GetProperty("content");
        var parts = content.GetProperty("parts");

        var result = new StringBuilder();

        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var text))
            {
                result.Append(text.GetString());
            }
        }

        var outputText = result.ToString();

        if (string.IsNullOrWhiteSpace(outputText))
        {
            throw new InvalidOperationException(
                "Gemini returned an empty response.");
        }

        return new AiCompletionResult(
            Content: outputText,
            Provider: "Gemini",
            Model: _options.Model);
    }

}
