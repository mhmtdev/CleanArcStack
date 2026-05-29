using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace CleanArcStack.API.Extensions;

/// <summary>
/// API Key kimlik doğrulama şeması işleyicisi.
/// Anahtarı X-Api-Key başlığından okur ve SHA-256 hash karşılaştırması yapar.
/// Tam implementasyon IApiKeyRepository bağımlılığı tamamlandığında eklenecek.
/// </summary>
public sealed class ApiKeyAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ApiKeyDefaults.HeaderName, out var apiKeyValues))
            return Task.FromResult(AuthenticateResult.NoResult());

        var apiKey = apiKeyValues.ToString();
        if (string.IsNullOrWhiteSpace(apiKey))
            return Task.FromResult(AuthenticateResult.NoResult());

        // TODO: IApiKeyRepository üzerinden SHA-256 hash doğrulaması yapılacak.
        // Tam implementasyon Identity katmanı tamamlandığında buraya eklenir.
        // Geçici: NoResult döndürülür — anahtar doğrulanmaz, sadece pipeline geçer.
        return Task.FromResult(AuthenticateResult.NoResult());
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.Append("WWW-Authenticate", ApiKeyDefaults.Scheme);
        return Task.CompletedTask;
    }
}

