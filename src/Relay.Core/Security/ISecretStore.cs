namespace Relay.Core.Security;

public static class SecretKeys
{
    public const string GeminiApiKey = "Relay:ApiKey:Gemini";
    public const string OpenAiApiKey = "Relay:ApiKey:OpenAi";
    public const string DeepLApiKey = "Relay:ApiKey:DeepL";
    public const string GoogleCloudApiKey = "Relay:ApiKey:GoogleCloud";
}

public interface ISecretStore
{
    void SetSecret(string key, string value);
    string? GetSecret(string key);
    void DeleteSecret(string key);
    bool HasSecret(string key);
    string StorageBackendName { get; }
}
