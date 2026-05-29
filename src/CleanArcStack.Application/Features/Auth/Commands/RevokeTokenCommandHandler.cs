using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed class RevokeTokenCommandHandler(IAuthService authService)
    : IRequestHandler<RevokeTokenCommand, Result>
{
    public async ValueTask<Result> Handle(RevokeTokenCommand request, CancellationToken cancellationToken)
        => await authService.RevokeTokenAsync(request.RefreshToken, cancellationToken);
}
