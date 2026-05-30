using CleanArcStack.Domain.Common;
using CleanArcStack.Domain.Repositories;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace CleanArcStack.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext dbContext, IPublisher publisher) : IUnitOfWork
{
    /// <summary>
    /// Tüm değişiklikleri kaydeder ve aggregate'lerden yükseltilmiş domain event'leri dispatch eder.
    /// Event'ler kaydetme işleminden SONRA dispatch edilir — başarılı commit garantisi sağlanır.
    /// </summary>
    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Kayıt öncesi event'leri topla ve temizle — EF Core retry durumunda çift dispatch önlenir.
        var aggregates = dbContext.ChangeTracker
            .Entries<AggregateRoot>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var domainEvents = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());

        var result = await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);

        // Başarılı commit sonrası domain event'leri yayınla
        foreach (var domainEvent in domainEvents)
            await publisher.Publish(domainEvent, ct).ConfigureAwait(false);

        return result;
    }
}

