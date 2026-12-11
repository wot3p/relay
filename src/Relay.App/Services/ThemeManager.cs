using System.Windows;
using Microsoft.Win32;
using Relay.Core.Models;
using Relay.Windows.Backdrop;

namespace Relay.App.Services;

public static class ThemeManager
{
    private const string ThemeDictionaryTag = "Themes/";
    public static bool IsCurrentlyDark { get; private set; } = true;
    public static DesignPreset CurrentDesign { get; private set; } = DesignPreset.Obsidian;

    public static bool IsPresetDark(DesignPreset preset) => preset switch
    {
        DesignPreset.Porcelain or DesignPreset.Alabaster => false,
        _ => true
    };

    public static bool ResolveIsDark(AppThemeMode mode, DesignPreset preset = DesignPreset.Obsidian) => mode switch
    {
        AppThemeMode.System => !IsWindowsLightThemeEnabled(),
        _ => IsPresetDark(preset)
    };

    public static void ApplyDesign(DesignPreset preset, AppThemeMode mode, BackdropStyle backdrop)
    {
        var effectivePreset = preset;
        if (mode == AppThemeMode.System)
        {
            var winIsLight = IsWindowsLightThemeEnabled();
            if (winIsLight && IsPresetDark(preset))
                effectivePreset = preset == DesignPreset.Espresso ? DesignPreset.Alabaster : DesignPreset.Porcelain;
            else if (!winIsLight && !IsPresetDark(preset))
                effectivePreset = preset == DesignPreset.Alabaster ? DesignPreset.Espresso : DesignPreset.Obsidian;
        }

        CurrentDesign = effectivePreset;
        var isDark = IsPresetDark(effectivePreset);
        IsCurrentlyDark = isDark;

        var app = Application.Current;
        if (app == null) return;

        var uriString = effectivePreset switch
        {
            DesignPreset.Porcelain => "Themes/LightTheme.xaml",
            DesignPreset.Midnight => "Themes/MidnightTheme.xaml",
            DesignPreset.Espresso => "Themes/EspressoTheme.xaml",
            DesignPreset.Alabaster => "Themes/AlabasterTheme.xaml",
            DesignPreset.Monolith => "Themes/MonolithTheme.xaml",
            DesignPreset.Terminal => "Themes/TerminalTheme.xaml",
            DesignPreset.Rosewood => "Themes/RosewoodTheme.xaml",
            _ => "Themes/DarkTheme.xaml"
        };

        var merged = app.Resources.MergedDictionaries;
        var existingIndex = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i].Source?.OriginalString.Contains(ThemeDictionaryTag, StringComparison.OrdinalIgnoreCase) == true)
            {
                existingIndex = i;
                break;
            }
        }

        var nextDict = new ResourceDictionary { Source = new Uri(uriString, UriKind.Relative) };
        if (existingIndex >= 0)
            merged[existingIndex] = nextDict;
        else
            merged.Insert(0, nextDict);

        foreach (Window win in app.Windows)
        {
            if (win.IsLoaded && win is not Relay.App.Windows.FloatingOverlayWindow)
                WindowBackdropHelper.ApplyBackdrop(win, isDark, backdrop);
        }
    }

    public static void ApplyTheme(AppThemeMode mode, BackdropStyle backdrop)
    {
        var preset = mode switch
        {
            AppThemeMode.Light => DesignPreset.Porcelain,
            AppThemeMode.Dark => DesignPreset.Obsidian,
            _ => CurrentDesign
        };
        ApplyDesign(preset, mode, backdrop);
    }

    private static bool IsWindowsLightThemeEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }
}
