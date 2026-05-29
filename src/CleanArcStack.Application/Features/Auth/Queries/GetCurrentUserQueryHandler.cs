using CleanArcStack.Application.Common.Interfaces;
using CleanArcStack.Application.Common.Models;
using CleanArcStack.Application.Features.Auth.DTOs;
using CleanArcStack.Domain.Entities;
using Mediator;
using Microsoft.AspNetCore.Identity;

namespace CleanArcStack.Application.Features.Auth.Queries;

public sealed class GetCurrentUserQueryHandler(
    ICurrentUser currentUser,
    UserManager<AppUser> userManager)
    : IRequestHandler<GetCurrentUserQuery, Result<UserResponse>>
{
    public async ValueTask<Result<UserResponse>> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Result<UserResponse>.Failure(AuthErrors.Unauthorized);

        var user = await userManager.FindByIdAsync(currentUser.UserId.ToString()!);
        if (user is null)
            return Result<UserResponse>.Failure(AuthErrors.UserNotFound);

        var roles = await userManager.GetRolesAsync(user);

        return Result<UserResponse>.Success(new UserResponse
        {
            Id = user.Id,
            Email = user.Email!,
            FirstName = user.FirstName,
            LastName = user.LastName,
            FullName = user.FullName,
            IsActive = user.IsActive,
            Roles = roles.ToList()
        });
    }
}
