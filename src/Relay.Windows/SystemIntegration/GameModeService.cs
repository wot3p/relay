using Relay.Core.Models;
using Relay.Windows.Automation;

namespace Relay.Windows.SystemIntegration;

/// <summary>
/// Ultra-lightweight Game Mode detector.
/// Checks ONLY the foreground window handle (zero Process.GetProcesses() scans, 0.00% CPU)
/// every 5 seconds when Auto-Detect is enabled, or activates immediately when toggled manually.
/// </summary>
public sealed class GameModeService : IDisposable
{
    private readonly Func<RelaySettings> _settingsAccessor;
    private readonly object _gate = new();
    private Timer? _timer;
    private bool _autoDetectedGame;
    private string _detectedGameName = string.Empty;
    private bool _isActive;

    public bool IsActive => _isActive;
    public string ActiveGameName => _detectedGameName;

    public event Action<bool, string>? GameModeChanged;

    public GameModeService(Func<RelaySettings> settingsAccessor)
    {
        _settingsAccessor = settingsAccessor;
        RefreshConfiguration();
    }

    public void RefreshConfiguration()
    {
        var settings = _settingsAccessor();
        lock (_gate)
        {
            if (settings.GameModeAutoDetect)
            {
                _timer ??= new Timer(OnTick, null, 2000, 5000);
            }
            else
            {
                _timer?.Dispose();
                _timer = null;
                _autoDetectedGame = false;
                _detectedGameName = string.Empty;
            }
        }

        EvaluateState();
    }

    private void OnTick(object? state)
    {
        try
        {
            var settings = _settingsAccessor();
            if (!settings.GameModeAutoDetect)
                return;

            var fg = AppIntegrationRegistry.DetectForegroundApp();
            var isGame = fg.Descriptor.Id.Equals("games", StringComparison.OrdinalIgnoreCase);
            var gameLabel = isGame
                ? (!string.IsNullOrWhiteSpace(fg.WindowTitle) ? fg.WindowTitle : fg.ProcessName)
                : string.Empty;

            if (gameLabel.Length > 28)
                gameLabel = gameLabel[..28].TrimEnd() + "…";

            _autoDetectedGame = isGame;
            _detectedGameName = gameLabel;
            EvaluateState();
        }
        catch
        {
            // Ignore transient Win32 foreground inspection failures
        }
    }

    private void EvaluateState()
    {
        var settings = _settingsAccessor();
        var nextActive = settings.GameModeManualEnabled || (settings.GameModeAutoDetect && _autoDetectedGame);
        var nextLabel = settings.GameModeManualEnabled && string.IsNullOrEmpty(_detectedGameName)
            ? "Manual"
            : _detectedGameName;

        bool changed;
        lock (_gate)
        {
            changed = nextActive != _isActive;
            _isActive = nextActive;
        }

        if (changed)
            GameModeChanged?.Invoke(nextActive, nextLabel);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }
}
