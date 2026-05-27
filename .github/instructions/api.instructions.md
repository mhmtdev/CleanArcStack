---
applyTo: "src/API/**,src/CleanArcStack.API/**"
---

# API Layer

Controllers are thin dispatchers. No business logic, no direct repository calls, no try/catch.

---

## Controller Pattern

All controllers inherit `ApiControllerBase` — never `ControllerBase` directly.

```csharp
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Authorize]
public sealed class OrdersController(IMediator mediator) : ApiControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        var result = await mediator.Send(new CreateOrderCommand(request.CustomerId, request.Items), ct);

        return result.IsSuccess
            ? CreatedResponse("GetOrderById", new { id = result.Value }, result.Value)
            : ErrorResponse(result.Error);
    }

    [HttpGet("{id:guid}", Name = "GetOrderById")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        FromResult(await mediator.Send(new GetOrderByIdQuery(id), ct));
}
```

## ApiControllerBase

```csharp
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected string TraceId => HttpContext.TraceIdentifier;

    protected IActionResult OkResponse<T>(T data) =>
        Ok(ApiResponse<T>.Ok(data, TraceId));

    protected IActionResult NoContentResponse() =>
        NoContent();

    protected IActionResult FromResult<T>(Result<T> result) =>
        result.IsSuccess
            ? OkResponse(result.Value)
            : ErrorResponse(result.Error);

    protected IActionResult FromResult(Result result) =>
        result.IsSuccess
            ? NoContentResponse()
            : ErrorResponse(result.Error);

    protected IActionResult CreatedResponse<T>(string routeName, object routeValues, T data) =>
        CreatedAtRoute(routeName, routeValues, ApiResponse<T>.Ok(data, TraceId));

    protected IActionResult PagedResponse<T>(PagedResult<T> paged) =>
        Ok(new ApiResponse<IReadOnlyList<T>>
        {
            Success = true,
            Data = paged.Items,
            TraceId = TraceId,
            Pagination = PaginationMeta.From(paged.Page, paged.PageSize, paged.TotalCount)
        });

    protected IActionResult ErrorResponse(Error error) =>
        StatusCode(MapStatus(error.Code),
            ApiResponse.Fail(new ApiError(error.Code, error.Description), TraceId));

    private static int MapStatus(string code) => code switch
    {
        var c when c.EndsWith("NotFound") => 404,
        var c when c.EndsWith("Conflict") => 409,
        var c when c.EndsWith("Unauthorized") => 401,
        var c when c.EndsWith("Forbidden") => 403,
        _ => 422
    };
}
```

---

## Global Exception Handler

API-facing messages must be written in **Turkish**.

```csharp
internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var traceId = ctx.TraceIdentifier;

        var (status, error) = ex switch
        {
            ValidationException ve => (422, new ApiError(
                "Validation.Failed",
                "Bir veya daha fazla doğrulama hatası oluştu.",
                ve.Errors.Select(e => new ApiErrorDetail(e.PropertyName, e.ErrorMessage)).ToList())),

            UnauthorizedAccessException => (401, new ApiError(
                "Auth.Unauthorized",
                "Kimlik doğrulama gerekli.")),

            OperationCanceledException => (408, new ApiError(
                "Request.Cancelled",
                "İstek iptal edildi.")),

            _ => (500, new ApiError(
                "Server.Error",
                "Beklenmeyen bir sunucu hatası oluştu."))
        };

        if (status >= 500)
            logger.LogError(ex, "Unhandled exception [{TraceId}]", traceId);
        else
            logger.LogWarning(ex, "Handled exception [{TraceId}]", traceId);

        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(ApiResponse.Fail(error, traceId), ct);
        return true;
    }
}
```

---

## Middleware Order — Keep Consistent

When the API runs behind Nginx, process forwarded headers before auth and redirect logic.

```csharp
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();

if (app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    ctx.Response.Headers.Append("X-Frame-Options", "DENY");
    ctx.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseRateLimiter();
app.UseMiddleware<ApiKeyMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<IdempotencyMiddleware>();

app.MapControllers();
```

Rules:
- `UseForwardedHeaders()` must run early.
- `ApiKeyMiddleware` runs before authentication schemes resolve the principal.
- `IdempotencyMiddleware` runs after auth so the cache key can include endpoint and caller context when needed.
- Do not reorder middleware casually; security and proxy behavior depend on this sequence.

---

## Authentication Setup

```csharp
services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),
            ClockSkew = TimeSpan.Zero
        };
    })
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthHandler>(ApiKeyDefaults.Scheme, _ => { });

services.AddAuthorization(options =>
{
    options.AddPolicy("JwtOrApiKey", policy => policy
        .AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, ApiKeyDefaults.Scheme)
        .RequireAuthenticatedUser());

    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));

    options.AddPolicy("MobileOnly", policy => policy
        .AddAuthenticationSchemes(ApiKeyDefaults.Scheme)
        .RequireClaim("client_type", "MobileIos", "MobileAndroid"));
});
```

---

## Auth Rules

- Access token → response body, short-lived (1h).
- Refresh token → `HttpOnly; Secure; SameSite=Strict` cookie only — never in body.
- API keys are stored as SHA-256 hex hash — never raw.
- `ClockSkew = TimeSpan.Zero` — no JWT grace period.
- Identity lockout: 5 failed attempts → 15 minutes.
- Add `[AllowAnonymous]` explicitly to every public endpoint.
- Register both schemes: JWT (default) and API key (named).

---

## Rate Limiting

```csharp
services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromMinutes(1);
    });

    options.AddFixedWindowLimiter("api", limiter =>
    {
        limiter.PermitLimit = 100;
        limiter.Window = TimeSpan.FromMinutes(1);
    });
});
```

---

## HTTP Idempotency

Generic HTTP idempotency belongs to the API layer.

Rules:
- `POST` endpoints must support the `Idempotency-Key` header when the operation is not naturally idempotent.
- `IdempotencyMiddleware` is responsible for detecting repeat requests and replaying the cached HTTP response.
- Store successful responses for 24 hours.
- Do not copy this same generic HTTP idempotency rule into every command handler.
- Add extra handler-level idempotency only for domain-specific or integration-driven duplicate protection.

---

## Rules

- `[ApiVersion("1.0")]` on every controller.
- Route template: `[Route("api/v{version:apiVersion}/[controller]")]`.
- No `try/catch` in controllers — `GlobalExceptionHandler` handles failures.
- CORS must use explicit origins in non-development environments.
- Every external dependency health check exposed by the API should be tagged with `"ready"` when appropriate.
- Every endpoint returns `ApiResponse<T>`; do not return naked payloads.
