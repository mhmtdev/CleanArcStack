namespace CleanArcStack.Infrastructure.Settings;

public sealed class TelemetrySettings
{
    public string ServiceName { get; init; } = "CleanArcStack.API";
    public string ServiceVersion { get; init; } = "1.0.0";
    public string? ApmServerUrl { get; init; }
    public string? ApmSecretToken { get; init; }

    /// <summary>OpenTelemetry tracing is enabled only when ApmServerUrl is configured.</summary>
    public bool Enabled => !string.IsNullOrWhiteSpace(ApmServerUrl);
}

