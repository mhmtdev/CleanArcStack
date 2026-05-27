namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>Önbelleklenebilir query'lerin uygulaması gereken arayüz.</summary>
public interface ICacheQuery
{
    string CacheKey { get; }
    TimeSpan Expiration { get; }
}

