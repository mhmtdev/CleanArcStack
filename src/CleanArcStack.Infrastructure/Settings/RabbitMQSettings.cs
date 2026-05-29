namespace CleanArcStack.Infrastructure.Settings;

public sealed class RabbitMQSettings
{
    public required string Host { get; init; }
    public string VirtualHost { get; init; } = "/";
    public required string Username { get; init; }
    public required string Password { get; init; }
}

