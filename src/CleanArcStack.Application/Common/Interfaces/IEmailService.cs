namespace CleanArcStack.Application.Common.Interfaces;

/// <summary>E-posta gönderimi için servis arayüzü.</summary>
public interface IEmailService
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

