namespace CleanArcStack.Domain.Exceptions;

public sealed class DomainException(string message) : Exception(message);

