using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using FluentValidation;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Commands;

public sealed record RefreshTokenCommand(string RefreshToken) : IRequest<Result<AuthResponse>>;

public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenCommandValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Yenileme belirteci zorunludur.");
    }
}

