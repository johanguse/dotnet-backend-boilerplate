using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Boilerplate.BuildingBlocks.Email;

/// <summary>Cloudflare Email Service credentials.</summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    public string? AccountId { get; init; }
    public string? ApiToken { get; init; }
    public string? From { get; init; }
}

public sealed record EmailMessage(string To, string Subject, string Html, string Text);

public interface IEmailSender
{
    /// <summary>Returns false when the message could not be sent. Never throws for delivery failures.</summary>
    Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

public sealed class CloudflareEmailSender(
    HttpClient http,
    IOptions<EmailOptions> options,
    IHostEnvironment environment,
    ILogger<CloudflareEmailSender> logger) : IEmailSender
{
    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var email = options.Value;
        if (string.IsNullOrWhiteSpace(email.AccountId) || string.IsNullOrWhiteSpace(email.ApiToken)
            || string.IsNullOrWhiteSpace(email.From))
        {
            // The body can carry an invitation token, so it is only logged on a developer machine.
            if (environment.IsDevelopment())
            {
                logger.LogWarning("Email not configured. Would send to {To}: {Text}", message.To, message.Text);
                return true;
            }

            logger.LogError("Email not configured; message to {To} dropped", message.To);
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://api.cloudflare.com/client/v4/accounts/{email.AccountId}/email/sending/send")
            {
                Content = JsonContent.Create(new
                {
                    from = email.From,
                    to = message.To,
                    subject = message.Subject,
                    html = message.Html,
                    text = message.Text,
                }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", email.ApiToken);
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("Email to {To} failed with status {Status}", message.To, (int)response.StatusCode);
            }

            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Email to {To} failed", message.To);
            return false;
        }
    }
}
