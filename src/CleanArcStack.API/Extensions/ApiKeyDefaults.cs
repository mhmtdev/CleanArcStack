namespace CleanArcStack.API.Extensions;

/// <summary>API Key kimlik doğrulama şeması sabitleri.</summary>
public static class ApiKeyDefaults
{
    /// <summary>Şema adı — AddScheme ve AddPolicy'de kullanılır.</summary>
    public const string Scheme = "ApiKey";

    /// <summary>API anahtarının okunduğu HTTP başlık adı.</summary>
    public const string HeaderName = "X-Api-Key";
}

