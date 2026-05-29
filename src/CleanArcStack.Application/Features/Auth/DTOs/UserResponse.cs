namespace CleanArcStack.Application.Features.Auth.DTOs;

public sealed record UserResponse
{
    public required Guid Id { get; init; }
    public required string Email { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string FullName { get; init; }
    public required bool IsActive { get; init; }
    public required IReadOnlyList<string> Roles { get; init; }
}

