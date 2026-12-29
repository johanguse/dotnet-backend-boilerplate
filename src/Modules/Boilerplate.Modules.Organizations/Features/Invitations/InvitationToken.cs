using System.Security.Cryptography;
using System.Text;

namespace Boilerplate.Modules.Organizations.Features;

internal static class InvitationToken
{
    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
