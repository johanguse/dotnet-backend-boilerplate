using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Boilerplate.BuildingBlocks.Web;

/// <summary>RFC 7807 body of every error, with "code" and "details" extensions.</summary>
public static class ApiProblem
{
    public static ProblemHttpResult Create(
        int status, string code, IReadOnlyDictionary<string, object?>? details = null, string? detail = null) =>
        TypedResults.Problem(
            statusCode: status,
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code, ["details"] = details });

    public static Task WriteErrorAsync(
        this HttpContext context,
        int status,
        string code,
        IReadOnlyDictionary<string, object?>? details = null,
        string? detail = null) =>
        Create(status, code, details, detail).ExecuteAsync(context);
}
