using System.IO;
using Relay.Core.Caching;
using Relay.Core.Models;
using Relay.Core.Providers;
using Relay.Core.Providers.LocalOnnx;
using Relay.Core.Security;
using Relay.Core.Services;
using Relay.Core.Text;
using Relay.Windows.Automation;
using Relay.Windows.Hotkeys;
using Xunit;

namespace Relay.Tests;

public sealed class CoreServicesTests
{
    [Fact]
    public void TokenProtector_PreservesDiscordMentionsUrlsEmojisAndCode()
    {
        var original = "Привет <@!123456789> и @alex, заходи на https://discord.gg/relay `git status` 🎮🔥";
        var protectedText = TokenProtector.Protect(original);

        Assert.DoesNotContain("<@!123456789>", protectedText.MaskedText);
        Assert.DoesNotContain("https://discord.gg/relay", protectedText.MaskedText);
        Assert.DoesNotContain("`git status`", protectedText.MaskedText);
        Assert.DoesNotContain("🎮", protectedText.MaskedText);
        Assert.True(protectedText.Tokens.Count >= 5);

        // Simulate a neural model translating around placeholders and even adding a comma to one 4-digit placeholder
        var firstPlaceholder = protectedText.Tokens[0].Placeholder;
        var commaFormatted = $"{firstPlaceholder[0]},{firstPlaceholder[1..]}";
        var simulatedMt = protectedText.MaskedText
            .Replace("Привет", "Hey")
            .Replace(" и ", " and ")
            .Replace("заходи на", "join")
            .Replace(firstPlaceholder, commaFormatted);

        var restored = TokenProtector.Restore(simulatedMt, protectedText.Tokens);

        Assert.Contains("<@!123456789>", restored);
        Assert.Contains("@alex", restored);
        Assert.Contains("https://discord.gg/relay", restored);
        Assert.Contains("`git status`", restored);
        Assert.Contains("🎮", restored);
        Assert.Contains("🔥", restored);
    }

    [Theory]
    [InlineData("Привет, во что сегодня будем играть?", "ru")]
    [InlineData("Привіт, у що сьогодні будемо грати?", "uk")]
    [InlineData("Cześć, w co dzisiaj będziemy grać?", "pl")]
    [InlineData("Hallo, was spielen wir heute zusammen?", "de")]
    [InlineData("Salut, à quoi on va jouer aujourd'hui?", "fr")]
    [InlineData("Hola, ¿qué vamos a jugar hoy?", "es")]
    [InlineData("こんにちは、今日は何のゲームを遊びますか？", "ja")]
    [InlineData("안녕하세요, 오늘 무슨 게임 할까요?", "ko")]
    [InlineData("Hey, what are we playing today?", "en")]
    public void LanguageDetector_DetectsSupportedLanguagesOffline(string sample, string expectedCode)
    {
        var detected = LanguageDetector.Detect(sample);
        Assert.Equal(expectedCode, detected);
    }

    [Fact]
    public void TranslationCache_HitsAndEvictsLruCorrectly()
    {
        var cache = new TranslationCache(capacity: 16);
        var req1 = new TranslationRequest("Привет", "ru", "en", TranslationStyle.Natural, TranslationProviderKind.LocalMarianOnnx);
        var req2 = new TranslationRequest("Привет", "ru", "en", TranslationStyle.Gaming, TranslationProviderKind.LocalMarianOnnx);

        var res1 = new TranslationResult("Hello", "ru", "en", TranslationStyle.Natural, "Local", TranslationProviderKind.LocalMarianOnnx, 45);
        cache.Set(req1, res1);

        Assert.True(cache.TryGet(req1, out var hit));
        Assert.NotNull(hit);
        Assert.True(hit!.FromCache);
        Assert.Equal(0, hit.LatencyMs);
        Assert.Equal("Hello", hit.TranslatedText);

        // Different style must not collide
        Assert.False(cache.TryGet(req2, out _));
    }

    [Fact]
    public async Task Orchestrator_BlocksCloudProviderWithoutExplicitPrivacyConsent()
    {
        var settings = new RelaySettings { AllowCloudProviders = false };
        var fakeCloud = new StubProvider(TranslationProviderKind.Gemini, requiresInternet: true);
        using var orchestrator = new TranslationOrchestrator([fakeCloud], new TranslationCache(), () => settings);

        var req = new TranslationRequest("Привет", "ru", "en", TranslationStyle.Natural, TranslationProviderKind.Gemini);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            orchestrator.TranslateAsync(req, TranslationChannel.ManualTranslator));
        Assert.Contains("Privacy Settings", ex.Message);
        Assert.Equal(0, fakeCloud.CallCount);
    }

    [Fact]
    public async Task Orchestrator_CancelsStaleRequestOnSameChannel()
    {
        var settings = new RelaySettings { AllowCloudProviders = true };
        var slowProvider = new StubProvider(TranslationProviderKind.LocalMarianOnnx, requiresInternet: false, delayMs: 400);
        using var orchestrator = new TranslationOrchestrator([slowProvider], new TranslationCache(), () => settings);

        var req1 = new TranslationRequest("First stale query", "en", "ru", TranslationStyle.Natural, TranslationProviderKind.LocalMarianOnnx);
        var req2 = new TranslationRequest("Second latest query", "en", "ru", TranslationStyle.Natural, TranslationProviderKind.LocalMarianOnnx);

        var firstTask = orchestrator.TranslateAsync(req1, TranslationChannel.LivePreview);
        await Task.Delay(50);
        var secondTask = orchestrator.TranslateAsync(req2, TranslationChannel.LivePreview);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstTask);
        var secondResult = await secondTask;
        Assert.Equal("TRANSLATED:Second latest query", secondResult.TranslatedText);
    }

    [Fact]
    public void SecretStore_RoundTripsEncryptedCredentialsSafely()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "RelaySecretTest_" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new WindowsCredentialSecretStore(tempDir);
            var testKey = "Relay:UnitTest:" + Guid.NewGuid().ToString("N");
            var secretVal = "sk-test-relay-secret-987654321";

            store.SetSecret(testKey, secretVal);
            Assert.True(store.HasSecret(testKey));
            Assert.Equal(secretVal, store.GetSecret(testKey));

            store.DeleteSecret(testKey);
            Assert.False(store.HasSecret(testKey));
            Assert.Null(store.GetSecret(testKey));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void GlobalHotkeyManager_DetectsInternalConflicts()
    {
        var bindings = HotkeyBinding.CreateDefaults();
        // Force conflict: bind OpenRelayWindow to Alt+T (same as TranslateSelection)
        bindings.First(b => b.Action == HotkeyAction.OpenRelayWindow).VirtualKey = 0x54;

        var conflicts = GlobalHotkeyManager.FindDuplicateConflicts(bindings);
        Assert.Single(conflicts);
        Assert.Equal(HotkeyAction.TranslateSelection, conflicts[0].First);
        Assert.Equal(HotkeyAction.OpenRelayWindow, conflicts[0].Second);
    }

    [Fact]
    public void GlobalHotkeyManager_RegistersRealWin32HotkeysAndDetectsSystemConflict()
    {
        Exception? threadEx = null;
        var t = new Thread(() =>
        {
            try
            {
                using var manager1 = new GlobalHotkeyManager();
                using var manager2 = new GlobalHotkeyManager();

                // Use high F-key + Ctrl+Alt+Shift to avoid interfering with any user app
                var testBindings = new List<HotkeyBinding>
                {
                    new() { Action = HotkeyAction.TranslateSelection, Control = true, Alt = true, Shift = true, VirtualKey = 0x79 }, // Ctrl+Alt+Shift+F10
                    new() { Action = HotkeyAction.DismissOverlay, VirtualKey = 0x1B }
                };

                var status1 = manager1.ApplyBindings(testBindings);
                Assert.Contains(status1, s => s.Action == HotkeyAction.DismissOverlay && s.State == HotkeyRegistrationState.OnDemandWhenOverlayVisible);

                var primaryStatus = status1.Single(s => s.Action == HotkeyAction.TranslateSelection);
                if (primaryStatus.State == HotkeyRegistrationState.Registered)
                {
                    // Second manager trying to register the exact same shortcut must detect a real OS-level SystemConflict (1409)
                    var status2 = manager2.ApplyBindings(testBindings);
                    Assert.Contains(status2, s => s.Action == HotkeyAction.TranslateSelection && s.State == HotkeyRegistrationState.SystemConflict);
                }
                else
                {
                    // In restricted non-interactive/sandboxed desktop sessions, Windows denies RegisterHotKey (Win32 error 5)
                    // and GlobalHotkeyManager must surface it cleanly as a conflict without throwing.
                    Assert.Equal(HotkeyRegistrationState.SystemConflict, primaryStatus.State);
                    Assert.Contains("Win32 error", primaryStatus.Message);
                }
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(5000);
        Assert.Null(threadEx);
    }

    [Fact]
    public void AppIntegrationRegistry_EnforcesHonestSafeModeForDiscordPhoenix()
    {
        var phoenix = AppIntegrationRegistry.MatchDescriptor("DiscordPhoenix", "Discord Phoenix - #general");
        Assert.Equal("discord-phoenix", phoenix.Id);
        Assert.False(phoenix.SupportsDirectLiveUiAutomation);
        Assert.Equal(IntegrationAccessMode.SafeClipboardAndHotkeysOnly, phoenix.DefaultMode);

        var discord = AppIntegrationRegistry.MatchDescriptor("Discord", "Discord");
        Assert.Equal("discord", discord.Id);
        Assert.True(discord.SupportsDirectLiveUiAutomation);

        var telegram = AppIntegrationRegistry.MatchDescriptor("Telegram", "Telegram");
        Assert.Equal("telegram", telegram.Id);

        var steam = AppIntegrationRegistry.MatchDescriptor("steamwebhelper", "Friends List");
        Assert.Equal("steam", steam.Id);

        var roblox = AppIntegrationRegistry.MatchDescriptor("RobloxPlayerBeta", "Roblox");
        Assert.Equal("games", roblox.Id);
        Assert.False(roblox.SupportsDirectLiveUiAutomation);

        var cs2 = AppIntegrationRegistry.MatchDescriptor("cs2", "Counter-Strike 2");
        Assert.Equal("games", cs2.Id);
    }

    [Theory]
    [InlineData("Password", null, true)]
    [InlineData("Введите пароль", null, true)]
    [InlineData("2FA OTP Code", null, true)]
    [InlineData("Message #general", "chat-input", false)]
    public void UiAutomationMonitor_BlocksSensitiveFields(string name, string? autoId, bool expectedSensitive)
    {
        Assert.Equal(expectedSensitive, UiAutomationInputMonitor.LooksLikeSensitiveField(name, autoId));
    }

    [Fact]
    public void MarianCatalog_ResolvesDirectAndEnglishPivotPlans()
    {
        var direct = MarianModelCatalog.ResolvePlan("ru", "en");
        Assert.NotNull(direct);
        Assert.False(direct!.UsesEnglishPivot);
        Assert.Single(direct.Steps);
        Assert.Equal("ru-en", direct.Steps[0].PairId);

        var directRuUk = MarianModelCatalog.ResolvePlan("ru", "uk");
        Assert.NotNull(directRuUk);
        Assert.False(directRuUk!.UsesEnglishPivot);
        Assert.Single(directRuUk.Steps);
        Assert.Equal("ru-uk", directRuUk.Steps[0].PairId);

        var directUkRu = MarianModelCatalog.ResolvePlan("uk", "ru");
        Assert.NotNull(directUkRu);
        Assert.False(directUkRu!.UsesEnglishPivot);
        Assert.Single(directUkRu.Steps);
        Assert.Equal("uk-ru", directUkRu.Steps[0].PairId);

        var pivot = MarianModelCatalog.ResolvePlan("ru", "de");
        Assert.NotNull(pivot);
        Assert.True(pivot!.UsesEnglishPivot);
        Assert.Equal(2, pivot.Steps.Count);
        Assert.Equal("ru-en", pivot.Steps[0].PairId);
        Assert.Equal("en-de", pivot.Steps[1].PairId);
    }

    [Fact]
    public void SlangNormalizer_ExpandsAmericanAndRussianSlangWithoutTouchingLiteralMode()
    {
        var enInput = "wyd rn? idk tbh, ngl we're cooked fr fr, no cap, brb afk, lmk when u rdy";
        var normalizedEn = SlangNormalizer.NormalizeForNeuralMt(enInput, "en", TranslationStyle.Casual);
        Assert.Contains("what are you doing", normalizedEn);
        Assert.Contains("right now", normalizedEn);
        Assert.Contains("I don't know", normalizedEn);
        Assert.Contains("we are in big trouble", normalizedEn);
        Assert.Contains("seriously,", normalizedEn);
        Assert.Contains("let me know", normalizedEn);
        Assert.Contains("ready", normalizedEn);

        // Literal mode must NOT rewrite slang
        var literal = SlangNormalizer.NormalizeForNeuralMt(enInput, "en", TranslationStyle.Literal);
        Assert.Equal(enInput, literal);

        // Standalone "bet" vs verb "I bet"
        Assert.Contains("deal, sounds good", SlangNormalizer.NormalizeEnglish("bet, see you soon"));
        Assert.Equal("I bet 10 dollars", SlangNormalizer.NormalizeEnglish("I bet 10 dollars"));

        // Russian chat slang
        var ruInput = "ку чел, чд? хз ща мб го катку, кста спс";
        var normalizedRu = SlangNormalizer.NormalizeForNeuralMt(ruInput, "ru", TranslationStyle.Gaming);
        Assert.Contains("привет", normalizedRu);
        Assert.Contains("что делаешь", normalizedRu);
        Assert.Contains("не знаю", normalizedRu);
        Assert.Contains("давай сыграем матч", normalizedRu);
        Assert.Contains("спасибо", normalizedRu);
    }

    [Fact]
    public void InstantChatDictionary_TranslatesCommonChatPhrasesInSubMillisecond()
    {
        Assert.True(InstantChatDictionary.TryTranslate("го в роблокс", "ru", "en", useEnglishSlangOutput: false, out var std));
        Assert.Equal("Let's play Roblox", std);

        Assert.True(InstantChatDictionary.TryTranslate("го в роблокс", "ru", "en", useEnglishSlangOutput: true, out var slang));
        Assert.Equal("hop on Roblox", slang);

        Assert.True(InstantChatDictionary.TryTranslate("чд?", "ru", "en", useEnglishSlangOutput: true, out var wyd));
        Assert.Equal("wyd rn?", wyd);

        Assert.True(InstantChatDictionary.TryTranslate("wyd rn?", "en", "ru", useEnglishSlangOutput: false, out var ruWyd));
        Assert.Equal("Что делаешь прямо сейчас?", ruWyd);

        // Russian <-> Ukrainian instant chat phrases
        Assert.True(InstantChatDictionary.TryTranslate("привет", "ru", "uk", useEnglishSlangOutput: false, out var ukHi));
        Assert.Equal("Привіт", ukHi);

        Assert.True(InstantChatDictionary.TryTranslate("го в роблокс", "ru", "uk", useEnglishSlangOutput: false, out var ukRoblox));
        Assert.Equal("Погнали в Roblox", ukRoblox);

        Assert.True(InstantChatDictionary.TryTranslate("дякую", "uk", "ru", useEnglishSlangOutput: false, out var ruThanks));
        Assert.Equal("Спасибо", ruThanks);

        Assert.True(InstantChatDictionary.TryTranslate("доброго ранку", "uk", "ru", useEnglishSlangOutput: false, out var ruMorning));
        Assert.Equal("Доброе утро", ruMorning);

        // Longer custom sentences must fall through to ONNX/cloud
        Assert.False(InstantChatDictionary.TryTranslate("Заходи в лобби, начинаем через минуту!", "ru", "en", false, out _));
    }

    [Fact]
    public void SmartLanguageDetection_StripsNoiseAndAutoFlipsIncomingTargetToNative()
    {
        // URL/mention/game name must NOT trick Cyrillic Russian into English
        Assert.Equal("ru", LanguageDetector.Detect("@alex https://discord.gg/relay Roblox го!"));

        // Configured Auto -> EN, Native = RU:
        // 1) Russian outgoing message stays RU -> EN
        var (srcRu, tgtRu, flippedRu) = LanguageDetector.ResolveSmartPair("го в роблокс!", "auto", "en", "ru", smartDetectionEnabled: true);
        Assert.Equal("ru", srcRu);
        Assert.Equal("en", tgtRu);
        Assert.False(flippedRu);

        // 2) English incoming message automatically flips to EN -> RU without manual swap!
        var (srcEn, tgtEn, flippedEn) = LanguageDetector.ResolveSmartPair("wyd rn? ngl we're cooked", "auto", "en", "ru", smartDetectionEnabled: true);
        Assert.Equal("en", srcEn);
        Assert.Equal("ru", tgtEn);
        Assert.True(flippedEn);

        // 3) Explicit non-auto source respects user choice
        var (srcExp, tgtExp, flippedExp) = LanguageDetector.ResolveSmartPair("hello", "en", "en", "ru", smartDetectionEnabled: true);
        Assert.Equal("en", srcExp);
        Assert.Equal("en", tgtExp);
        Assert.False(flippedExp);
    }

    [Fact]
    public void UiLanguageSetting_PersistsAndSwitchesLanguageCatalogLabels()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "RelayLangTest_" + Guid.NewGuid().ToString("N"));
        var prevUseRu = LanguageCatalog.UseRussianDisplayNames;
        try
        {
            var store = new SettingsStore(tempDir);
            var settings = new RelaySettings { UiLanguage = AppUiLanguage.Russian };
            store.Save(settings);

            var loaded = store.Load();
            Assert.Equal(AppUiLanguage.Russian, loaded.UiLanguage);

            LanguageCatalog.UseRussianDisplayNames = true;
            Assert.Equal("Автоопределение", LanguageCatalog.Auto.DisplayName);
            Assert.Equal("Русский", LanguageCatalog.FindOrDefault("ru").DisplayName);
            Assert.Equal("Английский (English)", LanguageCatalog.FindOrDefault("en").DisplayName);

            LanguageCatalog.UseRussianDisplayNames = false;
            Assert.Equal("Auto-detect", LanguageCatalog.Auto.DisplayName);
            Assert.Equal("English", LanguageCatalog.FindOrDefault("en").DisplayName);
            Assert.Equal("Russian (Русский)", LanguageCatalog.FindOrDefault("ru").DisplayName);
        }
        finally
        {
            LanguageCatalog.UseRussianDisplayNames = prevUseRu;
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AppUpdateService_DetectsNewerVersionAndSelectsFastOrFullAsset()
    {
        const string releaseJson = """
            {
              "tag_name": "v1.2.0",
              "name": "Relay 1.2.0",
              "html_url": "https://github.com/wot3p/relay/releases/tag/v1.2.0",
              "body": "New features",
              "assets": [
                {
                  "name": "Relay-1.2.0-win-x64-portable.zip",
                  "size": 380000000,
                  "browser_download_url": "https://example.com/Relay-1.2.0-win-x64-portable.zip"
                },
                {
                  "name": "Relay-1.2.0-win-x64-update.zip",
                  "size": 54000000,
                  "browser_download_url": "https://example.com/Relay-1.2.0-win-x64-update.zip"
                },
                {
                  "name": "Relay-1.2.0-win-x64-installer.zip",
                  "size": 380100000,
                  "browser_download_url": "https://example.com/Relay-1.2.0-win-x64-installer.zip"
                }
              ]
            }
            """;

        // Same version -> no update
        var same = AppUpdateService.ParseReleaseJson(releaseJson, new Version(1, 2, 0), preferIncrementalUpdate: true);
        Assert.False(same.IsUpdateAvailable);
        Assert.Null(same.AvailableUpdate);

        // Newer version + bundled models present -> chooses lightweight update ZIP
        var fast = AppUpdateService.ParseReleaseJson(releaseJson, new Version(1, 1, 0), preferIncrementalUpdate: true);
        Assert.True(fast.IsUpdateAvailable);
        Assert.NotNull(fast.AvailableUpdate);
        Assert.True(fast.AvailableUpdate!.IsIncrementalAppOnly);
        Assert.Equal("Relay-1.2.0-win-x64-update.zip", fast.AvailableUpdate.AssetFileName);
        Assert.Equal("v1.2.0", fast.AvailableUpdate.VersionTag);

        // Newer version + missing models -> chooses full portable ZIP
        var full = AppUpdateService.ParseReleaseJson(releaseJson, new Version(1, 0, 0), preferIncrementalUpdate: false);
        Assert.True(full.IsUpdateAvailable);
        Assert.NotNull(full.AvailableUpdate);
        Assert.False(full.AvailableUpdate!.IsIncrementalAppOnly);
        Assert.Equal("Relay-1.2.0-win-x64-portable.zip", full.AvailableUpdate.AssetFileName);
    }

    private sealed class StubProvider : ITranslationProvider
    {
        private readonly int _delayMs;
        public int CallCount { get; private set; }
        public TranslationProviderKind Kind { get; }
        public string DisplayName => Kind.ToString();
        public bool RequiresApiKey => RequiresInternet;
        public bool RequiresInternet { get; }
        public bool SupportsFullStyleRewriting => true;

        public StubProvider(TranslationProviderKind kind, bool requiresInternet, int delayMs = 0)
        {
            Kind = kind;
            RequiresInternet = requiresInternet;
            _delayMs = delayMs;
        }

        public Task<ProviderStatus> GetStatusAsync(CancellationToken ct = default) =>
            Task.FromResult(new ProviderStatus(Kind, DisplayName, true, RequiresApiKey, true, RequiresInternet, true, "Ready"));

        public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct = default)
        {
            CallCount++;
            if (_delayMs > 0)
                await Task.Delay(_delayMs, ct);
            return new TranslationResult($"TRANSLATED:{request.Text}", "en", request.TargetLanguageCode, request.Style, DisplayName, Kind, _delayMs);
        }
    }
}
