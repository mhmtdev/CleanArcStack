using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using CleanArcStack.Domain.Repositories;
using Mediator;

namespace CleanArcStack.Application.Features.Auth.Queries;

public sealed class GetCurrentUserQueryHandler(
    ICurrentUser currentUser,
    IUserRepository userRepository)
    : IRequestHandler<GetCurrentUserQuery, Result<UserResponse>>
{
    public async ValueTask<Result<UserResponse>> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Result<UserResponse>.Failure(AuthErrors.Unauthorized);

        var user = await userRepository.GetByIdAsync(currentUser.UserId.Value, cancellationToken);
        if (user is null)
            return Result<UserResponse>.Failure(AuthErrors.UserNotFound);

        var roles = await userRepository.GetRolesAsync(user, cancellationToken);

        return Result<UserResponse>.Success(new UserResponse
        {
            Id        = user.Id,
            Email     = user.Email!,
            FirstName = user.FirstName,
            LastName  = user.LastName,
            FullName  = user.FullName,
            IsActive  = user.IsActive,
            Roles     = [.. roles]
        });
    }
}
