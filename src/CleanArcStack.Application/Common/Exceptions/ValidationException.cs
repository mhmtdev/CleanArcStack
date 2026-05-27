namespace CleanArcStack.Application.Common.Exceptions;

public sealed class ValidationException(IReadOnlyList<ValidationError> errors)
    : Exception("Bir veya daha fazla doğrulama hatası oluştu.")
{
    public IReadOnlyList<ValidationError> Errors { get; } = errors;
}

public sealed record ValidationError(string PropertyName, string ErrorMessage);

