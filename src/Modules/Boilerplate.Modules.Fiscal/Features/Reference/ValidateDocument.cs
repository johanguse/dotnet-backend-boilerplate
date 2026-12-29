using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Fiscal.Features;

/// <summary>Members that do not apply are left out of the JSON.</summary>
public sealed record DocumentValidation(
    bool Valid,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Type = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Formatted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Message = null);

public static class ValidateDocument
{
    public static void MapValidateDocument(this RouteGroupBuilder fiscal) =>
        fiscal.MapGet("/validate-cpf-cnpj/{document}", Handle);

    private static Ok<DocumentValidation> Handle(string document)
    {
        var digits = new string([.. document.Where(char.IsAsciiDigit)]);
        if (digits.Length is not (11 or 14))
        {
            return TypedResults.Ok(new DocumentValidation(false, Message: "Document must be 11 digits (CPF) or 14 digits (CNPJ)"));
        }

        var type = digits.Length == 11 ? "cpf" : "cnpj";
        if (digits.Distinct().Count() == 1)
        {
            return TypedResults.Ok(new DocumentValidation(false, type, Message: "Invalid document"));
        }

        var formatted = type == "cpf"
            ? $"{digits[..3]}.{digits[3..6]}.{digits[6..9]}-{digits[9..]}"
            : $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}";
        return TypedResults.Ok(new DocumentValidation(true, type, formatted));
    }
}
