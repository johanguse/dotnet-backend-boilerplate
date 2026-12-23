using System.Text.Json;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Boilerplate.BuildingBlocks.Validation;

public static class ValidationProblems
{
    /// <summary>Shapes the failures of the built-in validation like every other API error.</summary>
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            if (context.ProblemDetails is not HttpValidationProblemDetails validation)
            {
                return;
            }

            context.HttpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            validation.Status = StatusCodes.Status422UnprocessableEntity;
            validation.Type = null;
            validation.Title = "Unprocessable Entity";
            validation.Extensions["code"] = ErrorCodes.GeneralValidationError;
            validation.Extensions["details"] = new
            {
                errors = validation.Errors
                    .SelectMany(entry => entry.Value.Select(message => new
                    {
                        field = JsonNamingPolicy.CamelCase.ConvertName(entry.Key),
                        type = "value_error",
                        message,
                    }))
                    .ToArray(),
            };
            validation.Errors.Clear();
        });
}
