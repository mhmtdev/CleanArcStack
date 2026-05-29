using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed class RefreshTokenCommandHandler(IAuthService authService)
    : IRequestHandler<RefreshTokenCommand, Result<AuthResponse>>
{
    public async ValueTask<Result<AuthResponse>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
        => await authService.RefreshTokenAsync(request.RefreshToken, cancellationToken);
}
