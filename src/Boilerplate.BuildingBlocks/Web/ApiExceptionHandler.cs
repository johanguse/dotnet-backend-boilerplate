using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Boilerplate.BuildingBlocks.Web;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        switch (exception)
        {
            case ApiException domain:
                logger.LogInformation("Request failed with {Code}: {Message}", domain.Code, domain.Message);
                await httpContext.WriteErrorAsync(domain.Status, domain.Code, domain.Details, domain.Message);
                break;

            // Malformed body or unparsable parameter. The received value is never echoed.
            case BadHttpRequestException:
                await httpContext.WriteErrorAsync(
                    StatusCodes.Status422UnprocessableEntity, ErrorCodes.GeneralValidationError);
                break;

            default:
                logger.LogError(exception, "Unhandled exception");
                await httpContext.WriteErrorAsync(
                    StatusCodes.Status500InternalServerError, ErrorCodes.GeneralUnknown);
                break;
        }

        return true;
    }
}
