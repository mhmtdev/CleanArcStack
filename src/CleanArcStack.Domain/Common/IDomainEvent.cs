using Mediator;

namespace CleanArcStack.Domain.Common;

/// <summary>Tüm domain event'lerinin uygulaması gereken temel arayüz.</summary>
public interface IDomainEvent : INotification
{
    Guid EventId => Guid.CreateVersion7();
    DateTime OccurredOn => DateTime.UtcNow;
}

