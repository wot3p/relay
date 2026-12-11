using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Relay.App.Services;
using Relay.App.ViewModels;
using Relay.App.Views;
using Relay.Windows.Backdrop;
using Relay.Windows.SystemIntegration;

namespace Relay.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly Dictionary<NavSection, UserControl> _lazyViews = new();

    public bool AllowActualClose { get; set; }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        MountSection(_viewModel.ActiveSection);
        IsVisibleChanged += (_, _) => _viewModel.SetTelemetryTimerActive(IsVisible);

        SourceInitialized += (_, _) =>
        {
            WindowBackdropHelper.ApplyBackdrop(
                this,
                ThemeManager.ResolveIsDark(viewModel.ThemeMode, viewModel.ActiveDesign),
                viewModel.BackdropMode);
        };
    }

    private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.ActiveSection))
            MountSection(_viewModel.ActiveSection);
    }

    private void MountSection(NavSection section)
    {
        if (!_lazyViews.TryGetValue(section, out var view))
        {
            view = section switch
            {
                NavSection.Overview => new OverviewView(),
                NavSection.Translator => new TranslatorView(),
                NavSection.Integrations => new IntegrationsView(),
                NavSection.Settings => new SettingsView(),
                _ => new OverviewView()
            };
            _lazyViews[section] = view;
        }
        PageHost.Content = view;
    }

    public void RestoreAndFocus()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        _viewModel.SetTelemetryTimerActive(true);
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void HideToTray_Click(object sender, RoutedEventArgs e) => HideToTrayAndTrim();

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!AllowActualClose && _viewModel.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            HideToTrayAndTrim();
        }
    }

    private void HideToTrayAndTrim()
    {
        Hide();
        _viewModel.SetTelemetryTimerActive(false);
        // Release non-active heavy views when tucked into the system tray and trim OS Working Set
        foreach (var section in _lazyViews.Keys.Where(k => k != _viewModel.ActiveSection).ToList())
            _lazyViews.Remove(section);

        _ = Task.Run(async () =>
        {
            await Task.Delay(250).ConfigureAwait(false);
            MemoryTrimmer.TrimWorkingSet(compactHeap: true);
        });
    }
}
