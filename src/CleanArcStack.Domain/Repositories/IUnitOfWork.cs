namespace CleanArcStack.Domain.Repositories;

/// <summary>Unit of work arayüzü — tüm değişiklikleri tek transaction'da kaydeder.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}

