using CleanArcStack.Application.Common.Models;
using FluentValidation.Results;

namespace CleanArcStack.Application.Common.Exceptions;

public sealed class AppException(Error error) : Exception(error.Description)
{
    public Error Error { get; } = error;
}

public sealed class NotFoundException(string entityName, object key)
    : Exception($"{entityName} with key '{key}' was not found.")
{
    public string EntityName { get; } = entityName;
    public object Key { get; } = key;
}

public sealed class ConflictException(string message) : Exception(message);

public sealed class ValidationException(IEnumerable<ValidationFailure> failures)
    : Exception("Bir veya daha fazla doğrulama hatası oluştu.")
{
    public IReadOnlyList<ValidationFailure> Errors { get; } = failures.ToList();
}