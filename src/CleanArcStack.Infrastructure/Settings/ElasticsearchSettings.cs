namespace CleanArcStack.Infrastructure.Settings;

public sealed class ElasticsearchSettings
{
    public required string Uri { get; init; }
    public required string Username { get; init; }
    public required string Password { get; init; }
    public string IndexName { get; init; } = "cleanarcstack-logs";
}

