namespace CleanArcStack.Infrastructure.Settings;

public sealed class ElasticsearchSettings
{
    public required string Url { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string IndexName { get; init; } = "cleanarcstack-logs";

    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(Username) &&
        !string.IsNullOrWhiteSpace(Password);
}

