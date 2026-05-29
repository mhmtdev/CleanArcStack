using CleanArcStack.Application.Common.Models;
using FluentValidation;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed record RevokeTokenCommand(string RefreshToken) : IRequest<Result>;

public sealed class RevokeTokenCommandValidator : AbstractValidator<RevokeTokenCommand>
{
    public RevokeTokenCommandValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Yenileme belirteci zorunludur.");
    }
}

