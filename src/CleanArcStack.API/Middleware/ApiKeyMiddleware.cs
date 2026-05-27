namespace CleanArcStack.API.Middleware;

/// <summary>
/// API anahtarı doğrulaması — SHA-256 hash kontrolü yapar, JWT auth'tan önce çalışır.
/// Tam implementasyon Infrastructure/Identity katmanına bağımlıdır.
/// </summary>
public sealed class ApiKeyMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // TODO: API key doğrulama implementasyonu
        await next(context);
    }
}

