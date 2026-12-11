using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Relay.App.ViewModels;
using Relay.Windows.Automation;
using Relay.Windows.Backdrop;

namespace Relay.App.Windows;

public partial class FloatingOverlayWindow : Window
{
    private bool _manuallyMoved;
    private bool _isHiding;

    public event Action<bool>? OverlayVisibilityChanged;

    public FloatingOverlayWindow(FloatingOverlayViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        SourceInitialized += (_, _) => WindowBackdropHelper.ConfigureNonActivatingOverlay(this);
    }

    public void ShowAtAnchor(ScreenAnchor? anchor)
    {
        _isHiding = false;
        var wasVisible = IsVisible;

        if (!wasVisible)
        {
            Opacity = 1;
            Show();
            OverlayVisibilityChanged?.Invoke(true);
        }

        UpdateLayout();

        if (anchor.HasValue && !_manuallyMoved)
        {
            var width = ActualWidth > 0 ? ActualWidth : Width;
            var height = ActualHeight > 0 ? ActualHeight : 168;
            var pos = ScreenPositionHelper.CalculateOverlayPositionDip(anchor.Value, width, height);
            Left = pos.X;
            Top = pos.Y;
        }
        else if (!wasVisible && !_manuallyMoved)
        {
            var work = SystemParameters.WorkArea;
            Left = work.Right - (ActualWidth > 0 ? ActualWidth : Width) - 20;
            Top = work.Bottom - (ActualHeight > 0 ? ActualHeight : 168) - 20;
        }

        AnimateIn();
    }

    public void DismissAnimated()
    {
        if (!IsVisible || _isHiding)
            return;

        _isHiding = true;
        _manuallyMoved = false;

        var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(110))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (_isHiding)
            {
                Hide();
                _isHiding = false;
                OverlayVisibilityChanged?.Invoke(false);
            }
        };

        OverlayRoot.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void AnimateIn()
    {
        var fade = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var slide = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        OverlayRoot.BeginAnimation(OpacityProperty, fade);
        OverlaySlide.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, slide);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            _manuallyMoved = true;
            DragMove();
        }
    }
}
