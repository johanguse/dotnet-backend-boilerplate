using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Boilerplate.BuildingBlocks.Web;

public static partial class RequestHeaders
{
    public const string CorrelationId = "X-Correlation-ID";

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")]
    private static partial Regex SafeId();

    /// <summary>Accepts or creates a correlation id, echoes it and adds it to every log entry.</summary>
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var received = context.Request.Headers[CorrelationId].ToString();
        var id = SafeId().IsMatch(received) ? received : Guid.CreateVersion7().ToString("N");

        // OnStarting survives the header reset done by the exception handler.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationId] = id;
            return Task.CompletedTask;
        });

        var logger = context.RequestServices.GetService(typeof(ILogger<HttpContext>)) as ILogger;
        using (logger?.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(context);
        }
    });

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            // The docs UI needs scripts and styles; the API itself serves only data.
            if (!context.Request.Path.StartsWithSegments("/docs"))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            return Task.CompletedTask;
        });
        return next(context);
    });
}
