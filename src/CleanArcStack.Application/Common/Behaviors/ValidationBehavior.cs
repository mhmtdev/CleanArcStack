using FluentValidation;
using Mediator;
using AppValidationException = CleanArcStack.Application.Common.Exceptions.ValidationException;

namespace CleanArcStack.Application.Common.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(
    IEnumerable<IValidator<TRequest>> validators
) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IMessage
{
    public async ValueTask<TResponse> Handle(
        TRequest message,
        CancellationToken ct,
        MessageHandlerDelegate<TRequest, TResponse> next)
    {
        if (!validators.Any())
            return await next(message, ct);

        var context = new ValidationContext<TRequest>(message);
        var results = await Task.WhenAll(
            validators.Select(v => v.ValidateAsync(context, ct)));

        var failures = results
            .SelectMany(r => r.Errors)
            .Where(f => f is not null)
            .ToList();

        if (failures.Count != 0)
            throw new AppValidationException(failures);  // Application custom exception → GlobalExceptionHandler → 422

        return await next(message, ct);
    }
}
