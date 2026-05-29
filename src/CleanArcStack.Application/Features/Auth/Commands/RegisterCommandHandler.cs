using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed class RegisterCommandHandler(IAuthService authService)
    : IRequestHandler<RegisterCommand, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(RegisterCommand request, CancellationToken cancellationToken)
        => await authService.RegisterAsync(
            request.Email,
            request.Password,
            request.FirstName,
            request.LastName,
            request.Role,
            cancellationToken);
}
