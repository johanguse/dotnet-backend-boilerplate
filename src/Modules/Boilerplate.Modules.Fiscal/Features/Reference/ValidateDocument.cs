using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Boilerplate.Modules.Fiscal.Features;

public static class ValidateDocument
{
    public static void MapValidateDocument(this RouteGroupBuilder fiscal) =>
        fiscal.MapGet("/validate-cpf-cnpj/{document}", Handle);

    private static IResult Handle(string document)
    {
        var digits = new string([.. document.Where(char.IsAsciiDigit)]);
        if (digits.Length is not (11 or 14))
        {
            return TypedResults.Ok(new { valid = false, message = "Document must be 11 digits (CPF) or 14 digits (CNPJ)" });
        }

        var type = digits.Length == 11 ? "cpf" : "cnpj";
        if (digits.Distinct().Count() == 1)
        {
            return TypedResults.Ok(new { valid = false, type, message = "Invalid document" });
        }

        var formatted = type == "cpf"
            ? $"{digits[..3]}.{digits[3..6]}.{digits[6..9]}-{digits[9..]}"
            : $"{digits[..2]}.{digits[2..5]}.{digits[5..8]}/{digits[8..12]}-{digits[12..]}";
        return TypedResults.Ok(new { valid = true, type, formatted });
    }
}
