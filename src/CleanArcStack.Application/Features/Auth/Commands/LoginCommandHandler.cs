using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed class LoginCommandHandler(IAuthService authService)
    : IRequestHandler<LoginCommand, Result<AuthResponse>>
{
    public async ValueTask<Result<AuthResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
        => await authService.LoginAsync(request.Email, request.Password, cancellationToken);
}
