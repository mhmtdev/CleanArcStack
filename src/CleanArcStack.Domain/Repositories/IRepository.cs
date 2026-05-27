using CleanArcStack.Domain.Common;

namespace CleanArcStack.Domain.Repositories;

/// <summary>Genel repository arayüzü — tüm aggregate'ler için temel CRUD operasyonları.</summary>
public interface IRepository<TEntity> where TEntity : BaseEntity
{
    Task<TEntity?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<TEntity>> GetAllAsync(CancellationToken ct = default);
    Task AddAsync(TEntity entity, CancellationToken ct = default);
    void Update(TEntity entity);
    void Remove(TEntity entity);
}

