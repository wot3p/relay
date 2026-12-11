using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Relay.App.ViewModels;
using Relay.Core.Models;

namespace Relay.App.Views;

public partial class SettingsView : UserControl
{
    private HotkeyItemViewModel? _recordingItem;

    public SettingsView()
    {
        InitializeComponent();
    }

    private void SaveApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.SaveProviderApiKey(ApiKeyPasswordBox.Password);
        ApiKeyPasswordBox.Clear();
    }

    private void ClearApiKey_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        ApiKeyPasswordBox.Clear();
        vm.ClearProviderApiKey();
    }

    private async void DownloadModel_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is FrameworkElement { DataContext: LocalModelItemViewModel item })
            await vm.DownloadLocalModelAsync(item);
    }

    private void CancelModelDownload_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: LocalModelItemViewModel item })
            item.CancelDownload();
    }

    private void DeleteModel_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && sender is FrameworkElement { DataContext: LocalModelItemViewModel item })
            vm.DeleteLocalModel(item);
    }

    private void RecordHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HotkeyItemViewModel item })
            return;

        if (_recordingItem != null && _recordingItem != item)
            _recordingItem.IsRecording = false;

        _recordingItem = item;
        item.IsRecording = true;
        Focus();
    }

    private void SettingsView_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_recordingItem == null || DataContext is not MainViewModel vm)
            return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        // Ignore standalone modifier key presses while user builds a chord
        if (key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        var mods = Keyboard.Modifiers;
        bool alt = (mods & ModifierKeys.Alt) != 0;
        bool ctrl = (mods & ModifierKeys.Control) != 0;
        bool shift = (mods & ModifierKeys.Shift) != 0;
        bool win = (mods & ModifierKeys.Windows) != 0;

        // Require at least one modifier for global hotkeys (except DismissOverlay / Function keys)
        var isFunctionKey = key is >= Key.F1 and <= Key.F24;
        if (_recordingItem.Action != HotkeyAction.DismissOverlay && !alt && !ctrl && !shift && !win && !isFunctionKey)
        {
            if (key == Key.Escape)
            {
                _recordingItem.IsRecording = false;
                _recordingItem = null;
                e.Handled = true;
            }
            return;
        }

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk <= 0) return;

        var target = _recordingItem;
        _recordingItem = null;
        vm.UpdateHotkeyBinding(target, alt, ctrl, shift, win, vk);
        e.Handled = true;
    }
}
