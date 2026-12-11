using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Relay.Core.Models;
using Relay.Core.Providers;
using Relay.Core.Security;
using Xunit;

namespace Relay.Tests;

public sealed class CloudProvidersTests
{
    [Fact]
    public async Task GeminiProvider_CallsV1InteractionsWithPrivacyStoreFalseAndNoTemperature()
    {
        HttpRequestMessage? capturedReq = null;
        string? capturedBody = null;

        var handler = new FakeHttpHandler(async (req, _) =>
        {
            capturedReq = req;
            capturedBody = await req.Content!.ReadAsStringAsync();

            var responseJson = """
            {
              "id": "int_test_1",
              "status": "completed",
              "steps": [
                {
                  "type": "model_output",
                  "content": [
                    {
                      "type": "text",
                      "text": "{\"detected_language\":\"ru\",\"translation\":\"Hey, what are we playing today? 8410\"}"
                    }
                  ]
                }
              ]
            }
            """;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        });

        var secrets = new InMemorySecretStore { [SecretKeys.GeminiApiKey] = "test-gemini-key" };
        var settings = new RelaySettings { GeminiModel = "gemini-4-hydrogen" };
        using var http = new HttpClient(handler);
        var provider = new GeminiTranslationProvider(http, secrets, () => settings);

        var result = await provider.TranslateAsync(new TranslationRequest(
            "Привет, во что сегодня будем играть? 🎮",
            "auto",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.Gemini,
            "Discord"));

        Assert.NotNull(capturedReq);
        Assert.Equal("https://generativelanguage.googleapis.com/v1/interactions", capturedReq!.RequestUri!.ToString());
        Assert.Equal("test-gemini-key", capturedReq.Headers.GetValues("x-goog-api-key").Single());

        using var reqDoc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("gemini-4-hydrogen", reqDoc.RootElement.GetProperty("model").GetString());
        Assert.False(reqDoc.RootElement.GetProperty("store").GetBoolean());
        Assert.False(reqDoc.RootElement.GetProperty("generation_config").TryGetProperty("temperature", out _));

        Assert.Equal("Hey, what are we playing today? 🎮", result.TranslatedText);
        Assert.Equal("ru", result.DetectedSourceLanguage);
    }

    [Fact]
    public async Task DeepLProvider_RoutesFreeKeyAndMapsFormality()
    {
        string? capturedUrl = null;
        string? capturedBody = null;

        var handler = new FakeHttpHandler(async (req, _) =>
        {
            capturedUrl = req.RequestUri!.ToString();
            capturedBody = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"translations":[{"detected_source_language":"EN","text":"Hallo zusammen!"}]}""",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        var secrets = new InMemorySecretStore { [SecretKeys.DeepLApiKey] = "demo-key:fx" };
        using var http = new HttpClient(handler);
        var provider = new DeepLTranslationProvider(http, secrets, () => new RelaySettings());

        var res = await provider.TranslateAsync(new TranslationRequest(
            "Hello everyone!",
            "auto",
            "de",
            TranslationStyle.Professional,
            TranslationProviderKind.DeepL));

        Assert.Equal("https://api-free.deepl.com/v2/translate", capturedUrl);
        using var doc = JsonDocument.Parse(capturedBody!);
        Assert.Equal("prefer_more", doc.RootElement.GetProperty("formality").GetString());
        Assert.Equal("Hallo zusammen!", res.TranslatedText);
        Assert.Equal("en", res.DetectedSourceLanguage);
    }

    [Fact]
    public async Task GoogleCloudProvider_UsesHeaderAuthAndRestoresTokens()
    {
        string? headerKey = null;
        var handler = new FakeHttpHandler((req, _) =>
        {
            headerKey = req.Headers.GetValues("X-Goog-Api-Key").Single();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"data":{"translations":[{"translatedText":"Hello 8410","detectedSourceLanguage":"ru"}]}}""",
                    Encoding.UTF8,
                    "application/json")
            });
        });

        var secrets = new InMemorySecretStore { [SecretKeys.GoogleCloudApiKey] = "gcp-test-key" };
        using var http = new HttpClient(handler);
        var provider = new GoogleCloudTranslationProvider(http, secrets);

        var res = await provider.TranslateAsync(new TranslationRequest(
            "Привет @discord",
            "auto",
            "en",
            TranslationStyle.Natural,
            TranslationProviderKind.GoogleCloud));

        Assert.Equal("gcp-test-key", headerKey);
        Assert.Equal("Hello @discord", res.TranslatedText);
        Assert.Equal("ru", res.DetectedSourceLanguage);
    }

    [Fact]
    public async Task OpenAiProvider_CallsChatCompletionsAndParsesStructuredJson()
    {
        string? authHeader = null;
        string? capturedUrl = null;
        var handler = new FakeHttpHandler((req, _) =>
        {
            capturedUrl = req.RequestUri!.ToString();
            authHeader = req.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"choices":[{"message":{"content":"{\"detected_language\":\"ru\",\"translation\":\"Queue up now 8410\"}"}}]}""",
                    Encoding.UTF8,
                    "application/json")
            });
        });

        var secrets = new InMemorySecretStore { [SecretKeys.OpenAiApiKey] = "sk-test-openai" };
        using var http = new HttpClient(handler);
        var provider = new OpenAiTranslationProvider(http, secrets, () => new RelaySettings { OpenAiModel = "gpt-4.1-mini" });

        var res = await provider.TranslateAsync(new TranslationRequest(
            "Запускай поиск 🎮",
            "auto",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.OpenAi));

        Assert.Equal("https://api.openai.com/v1/chat/completions", capturedUrl);
        Assert.Equal("Bearer sk-test-openai", authHeader);
        Assert.Equal("Queue up now 🎮", res.TranslatedText);
        Assert.Equal("ru", res.DetectedSourceLanguage);
    }

    [Fact]
    public async Task MyMemoryProvider_ProtectsGameNamesAppliesUsSlangAndRespectsPrivacyStatus()
    {
        string? capturedUrl = null;
        var handler = new FakeHttpHandler((req, _) =>
        {
            capturedUrl = req.RequestUri!.ToString();
            // Simulate API returning translated sentence with protected numeric placeholders intact
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"responseData":{"translatedText":"I don't know, what are you doing right now in 8411? 8410"}}""",
                    Encoding.UTF8,
                    "application/json")
            });
        });

        var settings = new RelaySettings { AllowCloudProviders = false };
        using var http = new HttpClient(handler);
        var provider = new MyMemoryTranslationProvider(http, () => settings);

        var blockedStatus = await provider.GetStatusAsync();
        Assert.False(blockedStatus.IsReady);

        settings.AllowCloudProviders = true;
        var readyStatus = await provider.GetStatusAsync();
        Assert.True(readyStatus.IsReady);

        var res = await provider.TranslateAsync(new TranslationRequest(
            "Не знаю, что ты делаешь прямо сейчас в роблоксе? 🎮",
            "auto",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.MyMemoryFreeOnline,
            "Discord",
            UseEnglishSlangOutput: true));

        Assert.NotNull(capturedUrl);
        Assert.Contains("api.mymemory.translated.net/get", capturedUrl);
        Assert.Contains("langpair=ru|en", Uri.UnescapeDataString(capturedUrl!));
        Assert.Contains("Roblox", res.TranslatedText);
        Assert.Contains("🎮", res.TranslatedText);
        Assert.Contains("idk", res.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wyd", res.TranslatedText, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class InMemorySecretStore : Dictionary<string, string>, ISecretStore
    {
        public string StorageBackendName => "InMemoryTest";
        public void SetSecret(string key, string value) => this[key] = value;
        public string? GetSecret(string key) => TryGetValue(key, out var v) ? v : null;
        public void DeleteSecret(string key) => Remove(key);
        public bool HasSecret(string key) => ContainsKey(key);
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;
        public FakeHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) =>
            _responder = responder;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _responder(request, cancellationToken);
    }
}
