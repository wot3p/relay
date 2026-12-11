using System.IO;
using Relay.Core.Models;
using Relay.Core.Providers.LocalOnnx;
using Xunit;
using Xunit.Abstractions;

namespace Relay.Tests;

public sealed class LocalMarianOnnxTests
{
    private readonly ITestOutputHelper _output;

    public LocalMarianOnnxTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task LocalMarianOnnx_TranslatesRussianToEnglishAndBackOffline_WhenModelsInstalled()
    {
        var repoModelsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "models-cache"));
        var localAppModelsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Relay",
            "models");
        var modelsDir = Directory.Exists(repoModelsDir) ? repoModelsDir : localAppModelsDir;

        var manager = new MarianModelManager(() => modelsDir);
        var ruEn = MarianModelCatalog.FindDirect("ru", "en")!;
        var enRu = MarianModelCatalog.FindDirect("en", "ru")!;

        if (!manager.IsInstalled(ruEn) || !manager.IsInstalled(enRu))
        {
            _output.WriteLine($"Local models not yet pre-populated at {modelsDir}; skipping live inference assertion.");
            return;
        }

        using var provider = new LocalMarianProvider(manager);

        var ruToEn = await provider.TranslateAsync(new TranslationRequest(
            "Привет, во что сегодня будем играть? @alex https://discord.gg/relay 🎮",
            "auto",
            "en",
            TranslationStyle.Natural,
            TranslationProviderKind.LocalMarianOnnx));

        _output.WriteLine($"RU -> EN ({ruToEn.LatencyMs} ms): {ruToEn.TranslatedText}");
        Assert.Equal("ru", ruToEn.DetectedSourceLanguage);
        Assert.Contains("play", ruToEn.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@alex", ruToEn.TranslatedText);
        Assert.Contains("https://discord.gg/relay", ruToEn.TranslatedText);
        Assert.Contains("🎮", ruToEn.TranslatedText);

        var enToRu = await provider.TranslateAsync(new TranslationRequest(
            "Good game, see you tomorrow!",
            "auto",
            "ru",
            TranslationStyle.Natural,
            TranslationProviderKind.LocalMarianOnnx));

        _output.WriteLine($"EN -> RU ({enToRu.LatencyMs} ms): {enToRu.TranslatedText}");
        Assert.Equal("en", enToRu.DetectedSourceLanguage);
        Assert.True(enToRu.TranslatedText.Any(c => c is >= '\u0400' and <= '\u04FF'),
            $"Expected Cyrillic Russian translation, got: {enToRu.TranslatedText}");

        // Real American slang & texting abbreviations -> Russian
        var slang1 = await provider.TranslateAsync(new TranslationRequest(
            "wyd rn? idk tbh, ngl we're cooked fr fr, brb afk",
            "auto",
            "ru",
            TranslationStyle.Casual,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"US SLANG 1 -> RU ({slang1.LatencyMs} ms): {slang1.TranslatedText}");
        Assert.Equal("en", slang1.DetectedSourceLanguage);
        Assert.DoesNotContain("wyd", slang1.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ngl", slang1.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("brb", slang1.TranslatedText, StringComparison.OrdinalIgnoreCase);

        var slang2 = await provider.TranslateAsync(new TranslationRequest(
            "no cap bro this game is fire, aight bet, lmk when u rdy",
            "auto",
            "ru",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"US SLANG 2 -> RU ({slang2.LatencyMs} ms): {slang2.TranslatedText}");
        Assert.Equal("en", slang2.DetectedSourceLanguage);
        Assert.DoesNotContain("кепк", slang2.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lmk", slang2.TranslatedText, StringComparison.OrdinalIgnoreCase);

        // Russian chat slang -> English
        var ruSlang = await provider.TranslateAsync(new TranslationRequest(
            "ку чел, чд? хз ща мб го катку, кста спс",
            "auto",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"RU SLANG -> EN ({ruSlang.LatencyMs} ms): {ruSlang.TranslatedText}");
        Assert.Equal("ru", ruSlang.DetectedSourceLanguage);
        Assert.Contains("thank", ruSlang.TranslatedText, StringComparison.OrdinalIgnoreCase);

        // Russian game names (Roblox / Robux / Minecraft / CS2) must NEVER become "robots"
        var robloxMsg = await provider.TranslateAsync(new TranslationRequest(
            "го в роблокс или майнкрафт, у меня есть робуксы 🎮",
            "auto",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"ROBLOX RU -> EN ({robloxMsg.LatencyMs} ms): {robloxMsg.TranslatedText}");
        Assert.Contains("Roblox", robloxMsg.TranslatedText);
        Assert.Contains("Minecraft", robloxMsg.TranslatedText);
        Assert.Contains("Robux", robloxMsg.TranslatedText);
        Assert.Contains("🎮", robloxMsg.TranslatedText);
        Assert.DoesNotContain("robots", robloxMsg.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("841", robloxMsg.TranslatedText);
        Assert.DoesNotContain("RLY", robloxMsg.TranslatedText, StringComparison.OrdinalIgnoreCase);

        // Russian -> English directly in American slang & abbreviations
        var ruToUsSlang = await provider.TranslateAsync(new TranslationRequest(
            "Привет, что ты делаешь сейчас? Я не знаю, го в роблокс, кстати спасибо, увидимся завтра!",
            "ru",
            "en",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx,
            UseEnglishSlangOutput: true));
        _output.WriteLine($"RU -> EN US SLANG ({ruToUsSlang.LatencyMs} ms): {ruToUsSlang.TranslatedText}");
        Assert.Contains("Roblox", ruToUsSlang.TranslatedText);
        Assert.Contains("thx", ruToUsSlang.TranslatedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tmrw", ruToUsSlang.TranslatedText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LocalMarianOnnx_TranslatesRussianToUkrainianAndBackOffline_WhenModelsInstalled()
    {
        var repoModelsDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "models-cache"));
        var localAppModelsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Relay",
            "models");
        var modelsDir = Directory.Exists(repoModelsDir) ? repoModelsDir : localAppModelsDir;

        var manager = new MarianModelManager(() => modelsDir);
        var ruUk = MarianModelCatalog.FindDirect("ru", "uk")!;
        var ukRu = MarianModelCatalog.FindDirect("uk", "ru")!;

        if (!manager.IsInstalled(ruUk) || !manager.IsInstalled(ukRu))
        {
            _output.WriteLine($"Local RU<->UK models not installed at {modelsDir}; skipping live inference assertion.");
            return;
        }

        using var provider = new LocalMarianProvider(manager);

        var ruToUk = await provider.TranslateAsync(new TranslationRequest(
            "Привет, во что сегодня будем играть в роблокс? Заходи в лобби через минуту! 🎮 @alex",
            "ru",
            "uk",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx));

        _output.WriteLine($"RU -> UK ({ruToUk.LatencyMs} ms): {ruToUk.TranslatedText}");
        Assert.Equal("ru", ruToUk.DetectedSourceLanguage);
        Assert.Equal("uk", ruToUk.TargetLanguage);
        Assert.Contains("Roblox", ruToUk.TranslatedText);
        Assert.Contains("🎮", ruToUk.TranslatedText);
        Assert.Contains("@alex", ruToUk.TranslatedText);
        Assert.Contains(ruToUk.TranslatedText, c => c is >= '\u0400' and <= '\u04FF');

        var ukToRu = await provider.TranslateAsync(new TranslationRequest(
            "Привіт, у що сьогодні будемо грати в майнкрафт? Заходь у лобі через хвилину! 🔥 @alex",
            "uk",
            "ru",
            TranslationStyle.Gaming,
            TranslationProviderKind.LocalMarianOnnx));

        _output.WriteLine($"UK -> RU ({ukToRu.LatencyMs} ms): {ukToRu.TranslatedText}");
        Assert.Equal("uk", ukToRu.DetectedSourceLanguage);
        Assert.Equal("ru", ukToRu.TargetLanguage);
        Assert.Contains("Minecraft", ukToRu.TranslatedText);
        Assert.Contains("🔥", ukToRu.TranslatedText);
        Assert.Contains("@alex", ukToRu.TranslatedText);
        Assert.Contains(ukToRu.TranslatedText, c => c is >= '\u0400' and <= '\u04FF');

        var ruEveryday = await provider.TranslateAsync(new TranslationRequest(
            "Спасибо большое за помощь, напиши мне когда освободишься!",
            "ru",
            "uk",
            TranslationStyle.Natural,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"RU -> UK Everyday ({ruEveryday.LatencyMs} ms): {ruEveryday.TranslatedText}");
        Assert.Contains(ruEveryday.TranslatedText, c => c is 'і' or 'ї' or 'є' or 'І' or 'Ї' or 'Є');

        var ukEveryday = await provider.TranslateAsync(new TranslationRequest(
            "Дякую велике за допомогу, напиши мені коли звільнишся!",
            "uk",
            "ru",
            TranslationStyle.Natural,
            TranslationProviderKind.LocalMarianOnnx));
        _output.WriteLine($"UK -> RU Everyday ({ukEveryday.LatencyMs} ms): {ukEveryday.TranslatedText}");
        Assert.Contains("Спасибо", ukEveryday.TranslatedText, StringComparison.OrdinalIgnoreCase);
    }
}
