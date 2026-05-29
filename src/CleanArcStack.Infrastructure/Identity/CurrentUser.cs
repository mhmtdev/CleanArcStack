using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CleanArcStack.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http;

namespace CleanArcStack.Infrastructure.Identity;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            var value = Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub)
                     ?? Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string? Email
        => Principal?.FindFirstValue(JwtRegisteredClaimNames.Email)
        ?? Principal?.FindFirstValue(ClaimTypes.Email);

    public bool IsAuthenticated
        => Principal?.Identity?.IsAuthenticated is true;

    public bool IsApiKeyClient
        => Principal?.Identity?.AuthenticationType == ApiKeyAuthHandler.SchemeName;

    public IReadOnlyList<string> Roles
        => Principal?.Claims
               .Where(c => c.Type == ClaimTypes.Role)
               .Select(c => c.Value)
               .ToList()
           ?? [];
}

