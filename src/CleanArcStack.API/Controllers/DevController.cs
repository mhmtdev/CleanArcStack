using Asp.Versioning;
using CleanArcStack.Domain.Repositories;
using CleanArcStack.Infrastructure.Persistence.Seeders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CleanArcStack.API.Controllers;

/// <summary>
/// Sadece Development ortamında kullanılabilir yardımcı endpoint'ler.
/// Production'da tüm action'lar 404 döner.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/dev")]
[AllowAnonymous]
public sealed class DevController(
    IWebHostEnvironment env,
    IApiKeyRepository apiKeyRepository,
    IUnitOfWork unitOfWork
) : ApiControllerBase
{
    /// <summary>
    /// Seed API key'lerini sıfırlar ve yeni ham değerlerini döner.
    /// ⚠️ Yalnızca Development — Production'da 404 döner.
    /// </summary>
    [HttpPost("api-keys/regenerate")]
    public async Task<IActionResult> RegenerateApiKeys(CancellationToken ct)
    {
        if (!env.IsDevelopment())
            return NotFound();

        var results = await ApiKeySeeder.RegenerateAsync(apiKeyRepository, unitOfWork);

        var response = results.Select(r => new
        {
            r.Name,
            r.ClientType,
            r.RawKey,
            Usage = $"X-Api-Key: {r.RawKey}"
        });

        return OkResponse(response);
    }
}
