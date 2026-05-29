using CleanArcStack.API.Common;
using CleanArcStack.Application.Features.Auth.Commands;
using CleanArcStack.Application.Features.Auth.Queries;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CleanArcStack.API.Controllers;

[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
public sealed class AuthController(IHostEnvironment env, TimeProvider timeProvider) : ApiControllerBase
{
    private const string RefreshTokenCookieName = "refreshToken";

    // Path must match the versioned route prefix so the browser includes
    // the cookie when calling /api/v1/auth/refresh and /api/v1/auth/revoke.
    // Secure is relaxed in Development so HTTP (localhost) works without TLS.
    private CookieOptions RefreshCookieOptions => new()
    {
        HttpOnly  = true,
        Secure    = !env.IsDevelopment(),
        SameSite  = SameSiteMode.Strict,
        Expires   = timeProvider.GetUtcNow().Add(TimeSpan.FromDays(7)),
        Path      = "/api/v1/auth"
    };

    /// <summary>Authenticate with email and password.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginCommand command, CancellationToken ct)
    {
        var result = await Sender.Send(command, ct);
        if (result.IsFailure)
            return ErrorResponse(result.Error);

        ArgumentNullException.ThrowIfNull(result.Value);

        Response.Cookies.Append(RefreshTokenCookieName, result.Value.RefreshToken, RefreshCookieOptions);

        // Do NOT return refresh token in the body
        var body = result.Value with { RefreshToken = string.Empty };
        return OkResponse(body);
    }

    /// <summary>Register a new user account.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Register([FromBody] RegisterCommand command, CancellationToken ct)
    {
        var result = await Sender.Send(command, ct);
        if (result.IsFailure)
            return ErrorResponse(result.Error);

        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<object>.Ok(new { UserId = result.Value }, TraceId));
    }

    /// <summary>Issue a new token pair using the HttpOnly refresh token cookie.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];
        if (string.IsNullOrWhiteSpace(refreshToken))
            return StatusCode(StatusCodes.Status401Unauthorized,
                ApiResponse.Fail(new ApiError("Auth.MissingToken", "Yenileme belirteci çerezi bulunamadı."), TraceId));

        var result = await Sender.Send(new RefreshTokenCommand(refreshToken), ct);
        if (result.IsFailure)
            return ErrorResponse(result.Error);

        ArgumentNullException.ThrowIfNull(result.Value);

        Response.Cookies.Append(RefreshTokenCookieName, result.Value.RefreshToken, RefreshCookieOptions);

        var body = result.Value with { RefreshToken = string.Empty };
        return OkResponse(body);
    }

    /// <summary>Revoke the current refresh token (logout).</summary>
    [HttpPost("revoke")]
    [Authorize]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(CancellationToken ct)
    {
        var refreshToken = Request.Cookies[RefreshTokenCookieName];
        if (string.IsNullOrWhiteSpace(refreshToken))
            return NoContentResponse();

        await Sender.Send(new RevokeTokenCommand(refreshToken), ct);

        Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions { Path = "/api/v1/auth" });
        return NoContentResponse();
    }

    /// <summary>Get the currently authenticated user's profile.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken ct)
        => FromResult(await Sender.Send(new GetCurrentUserQuery(), ct));
}

