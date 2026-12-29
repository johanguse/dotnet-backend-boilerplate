using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text.Json;
using Boilerplate.BuildingBlocks;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.Extensions.Options;

namespace Boilerplate.Api.Endpoints;

public sealed class ChatOptions
{
    public const string Section = "Chat";

    public string? ApiKey { get; init; }
    public string Model { get; init; } = "openai/gpt-4o-mini";
    public int MaxTokens { get; init; } = 1024;
}

public sealed record ChatMessage
{
    [Required, AllowedValues("user", "assistant", "system")] public required string Role { get; init; }
    [Required(AllowEmptyStrings = true), MaxLength(32_000)] public required string Content { get; init; }
}

public sealed record ChatRequest
{
    [Required, MinLength(1), MaxLength(100)] public required List<ChatMessage> Messages { get; init; }
}

public static class ChatEndpoints
{
    public const string Client = "openrouter";

    public static void MapChatEndpoints(this IEndpointRouteBuilder routes) =>
        routes.MapPost("/chat/stream", StreamAsync).WithTags("chat").RequireAuthorization();

    /// <summary>Relays an OpenRouter completion as a plain text stream.</summary>
    private static async Task StreamAsync(
        ChatRequest request, HttpContext context, IHttpClientFactory clients, IOptions<ChatOptions> options,
        IOptions<FrontendOptions> frontend, CancellationToken ct)
    {
        var chat = options.Value;
        if (string.IsNullOrWhiteSpace(chat.ApiKey))
        {
            throw ApiException.Unavailable("Chat is not configured");
        }

        using var client = clients.CreateClient(Client);
        using var upstream = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions")
        {
            Content = JsonContent.Create(new
            {
                model = chat.Model,
                messages = request.Messages.Select(m => new { role = m.Role, content = m.Content }),
                stream = true,
                max_tokens = chat.MaxTokens,
            }),
        };
        upstream.Headers.Authorization = new AuthenticationHeaderValue("Bearer", chat.ApiKey);
        upstream.Headers.Add("HTTP-Referer", frontend.Value.Url);
        using var response = await client.SendAsync(upstream, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new ApiException("CHAT_UPSTREAM_ERROR", 502, $"OpenRouter returned {(int)response.StatusCode}");
        }

        context.Response.ContentType = "text/plain; charset=utf-8";
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct));
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (Content(line) is { } text)
            {
                await context.Response.WriteAsync(text, ct);
                await context.Response.Body.FlushAsync(ct);
            }
        }
    }

    private static string? Content(string line)
    {
        if (!line.StartsWith("data: ", StringComparison.Ordinal) || line.EndsWith("[DONE]", StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var json = JsonDocument.Parse(line.AsMemory(6));
            return json.RootElement.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0
                && choices[0].TryGetProperty("delta", out var delta) && delta.TryGetProperty("content", out var content)
                    ? content.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
