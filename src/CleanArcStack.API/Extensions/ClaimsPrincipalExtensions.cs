using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace CleanArcStack.API.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(JwtRegisteredClaimNames.Sub)
                 ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : null;
    }

    public static string? GetEmail(this ClaimsPrincipal principal)
        => principal.FindFirstValue(JwtRegisteredClaimNames.Email)
        ?? principal.FindFirstValue(ClaimTypes.Email);

    public static bool IsApiKeyClient(this ClaimsPrincipal principal)
        => principal.Identity?.AuthenticationType == ApiKeyDefaults.Scheme;
}

