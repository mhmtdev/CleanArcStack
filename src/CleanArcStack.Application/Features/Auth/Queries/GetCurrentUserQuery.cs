using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using FluentValidation;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Queries;

public sealed record GetCurrentUserQuery : IRequest<Result<UserResponse>>;

/// <summary>No fields to validate — exists to satisfy the validator-per-query rule.</summary>
public sealed class GetCurrentUserQueryValidator : AbstractValidator<GetCurrentUserQuery>
{
    public GetCurrentUserQueryValidator() { }
}

