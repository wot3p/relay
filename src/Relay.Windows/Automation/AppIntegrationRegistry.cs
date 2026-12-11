using System.Diagnostics;
using Relay.Windows.Interop;

namespace Relay.Windows.Automation;

public enum IntegrationAccessMode
{
    UiAutomationWithClipboardFallback = 0,
    SafeClipboardAndHotkeysOnly = 1
}

public sealed record AppIntegrationDescriptor(
    string Id,
    string Name,
    string Category,
    string[] ProcessNames,
    string[] TitleKeywords,
    IntegrationAccessMode DefaultMode,
    bool SupportsDirectLiveUiAutomation,
    string MechanismLabel,
    string CapabilitiesSummary,
    string TechnicalBoundaryNote);

public sealed record ActiveAppContext(
    AppIntegrationDescriptor Descriptor,
    IntPtr WindowHandle,
    int ProcessId,
    string ProcessName,
    string WindowTitle);

public static class AppIntegrationRegistry
{
    public static readonly IReadOnlyList<AppIntegrationDescriptor> All =
    [
        new(
            Id: "discord",
            Name: "Discord",
            Category: "Voice & Community Chat",
            ProcessNames: ["Discord", "DiscordPTB", "DiscordCanary", "DiscordDevelopment"],
            TitleKeywords: ["Discord"],
            DefaultMode: IntegrationAccessMode.UiAutomationWithClipboardFallback,
            SupportsDirectLiveUiAutomation: true,
            MechanismLabel: "UI Automation + Safe Clipboard",
            CapabilitiesSummary: "Live preview near the message box when Chromium accessibility is active, incoming selection translation (Alt+T), and instant outgoing replacement (Alt+G) with Undo.",
            TechnicalBoundaryNote: "Never modifies Discord files, never reads tokens, never injects code, and never inspects chat history in the background."
        ),
        new(
            Id: "discord-phoenix",
            Name: "Discord Phoenix",
            Category: "Custom / Hardened Client",
            ProcessNames: ["DiscordPhoenix", "Phoenix", "Vesktop", "ArmCord"],
            TitleKeywords: ["Discord Phoenix", "Phoenix"],
            DefaultMode: IntegrationAccessMode.SafeClipboardAndHotkeysOnly,
            SupportsDirectLiveUiAutomation: false,
            MechanismLabel: "Safe Clipboard + Hotkeys Mode",
            CapabilitiesSummary: "Verified safe mode using explicit text selection, clipboard preservation, Alt+T incoming preview, and Alt+G outgoing translate & replace with Undo.",
            TechnicalBoundaryNote: "Direct input-box UI Automation is intentionally disabled by default because custom/hardened Electron builds restrict accessible edit hooks. Relay never simulates unsupported live access."
        ),
        new(
            Id: "telegram",
            Name: "Telegram",
            Category: "Desktop Messenger",
            ProcessNames: ["Telegram", "Unigram", "AyuGram", "Kotatogram"],
            TitleKeywords: ["Telegram"],
            DefaultMode: IntegrationAccessMode.UiAutomationWithClipboardFallback,
            SupportsDirectLiveUiAutomation: true,
            MechanismLabel: "UI Automation + Safe Clipboard",
            CapabilitiesSummary: "Reads only the focused compose field in Live mode via Windows UI Automation, positions the overlay near the input box, and supports Alt+T / Alt+G with Undo.",
            TechnicalBoundaryNote: "Ignores locked/passcode fields automatically and never reads chat threads or background windows."
        ),
        new(
            Id: "steam",
            Name: "Steam",
            Category: "Gaming Platform & Chat",
            ProcessNames: ["steam", "steamwebhelper"],
            TitleKeywords: ["Steam", "Friends List", "Chat"],
            DefaultMode: IntegrationAccessMode.UiAutomationWithClipboardFallback,
            SupportsDirectLiveUiAutomation: true,
            MechanismLabel: "Desktop Chat + Safe Hotkeys",
            CapabilitiesSummary: "Works in Steam desktop chat, friend windows, and borderless windowed games via Alt+T / Alt+G and UI Automation where CEF exposes edit elements.",
            TechnicalBoundaryNote: "Fullscreen-exclusive DirectX in-game overlays cannot host external desktop windows without graphics hooking/injection, which Relay strictly avoids."
        ),
        new(
            Id: "games",
            Name: "PC Games (Roblox, Minecraft, CS2…)",
            Category: "Borderless & Windowed Games",
            ProcessNames:
            [
                "RobloxPlayerBeta", "RobloxStudioBeta", "Windows10Universal",
                "Minecraft.Windows", "javaw", "cs2", "dota2",
                "VALORANT-Win64-Shipping", "FortniteClient-Win64-Shipping",
                "r5apex", "GTA5", "RustClient", "EscapeFromTarkov",
                "Overwatch", "TslGame", "GenshinImpact", "League of Legends",
                "Lethal Company", "Phasmophobia", "Terraria", "DeadByDaylight-Win64-Shipping",
                "aces", "helldivers2", "Marvel-Win64-Shipping", "DayZ_x64"
            ],
            TitleKeywords: ["Roblox", "Minecraft", "Counter-Strike", "VALORANT", "Dota 2", "Fortnite"],
            DefaultMode: IntegrationAccessMode.SafeClipboardAndHotkeysOnly,
            SupportsDirectLiveUiAutomation: false,
            MechanismLabel: "Game Chat Hotkeys (Hardware ScanCodes)",
            CapabilitiesSummary: "Press Alt+G right inside a game chat bar (Roblox, Minecraft, CS2, etc.) to auto-select, translate, and replace your typed message using hardware keyboard scan codes — without sending or injecting DLLs.",
            TechnicalBoundaryNote: "Use Borderless Windowed or Windowed mode so the floating overlay can render above the game. Anti-cheat safe: zero DLL injection, zero memory reading."
        ),
        new(
            Id: "universal",
            Name: "Universal Mode",
            Category: "Any Windows App",
            ProcessNames: [],
            TitleKeywords: [],
            DefaultMode: IntegrationAccessMode.UiAutomationWithClipboardFallback,
            SupportsDirectLiveUiAutomation: true,
            MechanismLabel: "UI Automation + Safe Clipboard",
            CapabilitiesSummary: "Works across Chrome, Edge, Firefox, Slack, WhatsApp, Notion, VS Code, Notepad, and standard Win32/WPF/WinUI text controls.",
            TechnicalBoundaryNote: "Uses supported Windows Accessibility APIs and explicit user-triggered shortcuts only. Password inputs are always excluded."
        )
    ];

    public static AppIntegrationDescriptor Universal => All[^1];

    public static AppIntegrationDescriptor FindById(string id) =>
        All.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ?? Universal;

    public static ActiveAppContext DetectForegroundApp()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return new ActiveAppContext(Universal, IntPtr.Zero, 0, string.Empty, string.Empty);

        _ = NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        var title = NativeMethods.ReadWindowTitle(hwnd);
        var procName = TryGetProcessName((int)pid);

        var matched = MatchDescriptor(procName, title);
        return new ActiveAppContext(matched, hwnd, (int)pid, procName, title);
    }

    public static HashSet<string> DetectRunningIntegrationIds()
    {
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "universal" };
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var name = proc.ProcessName;
                    var title = string.Empty;
                    try { title = proc.MainWindowTitle ?? string.Empty; } catch { }

                    var desc = MatchDescriptor(name, title);
                    if (desc.Id != "universal")
                        running.Add(desc.Id);
                }
                catch
                {
                    // Skip inaccessible system processes
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
            // Return universal fallback
        }

        return running;
    }

    public static AppIntegrationDescriptor MatchDescriptor(string processName, string windowTitle)
    {
        // Check Discord Phoenix before standard Discord so title/process matches resolve accurately
        var phoenix = FindById("discord-phoenix");
        if (phoenix.ProcessNames.Any(p => p.Equals(processName, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(windowTitle) &&
             phoenix.TitleKeywords.Any(k => windowTitle.Contains(k, StringComparison.OrdinalIgnoreCase))))
        {
            return phoenix;
        }

        foreach (var desc in All)
        {
            if (desc.Id is "universal" or "discord-phoenix")
                continue;

            if (desc.ProcessNames.Any(p => p.Equals(processName, StringComparison.OrdinalIgnoreCase)))
                return desc;

            if (desc.Id == "games" &&
                !string.IsNullOrEmpty(windowTitle) &&
                desc.TitleKeywords.Any(k => windowTitle.Contains(k, StringComparison.OrdinalIgnoreCase)))
                return desc;
        }

        return Universal;
    }

    private static string TryGetProcessName(int pid)
    {
        if (pid <= 0) return string.Empty;
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }
}
