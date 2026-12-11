using System.Windows;
using System.Windows.Input;
using Relay.App.ViewModels;
using Relay.Windows.Automation;

namespace Relay.App.Windows;

public partial class QuickTranslateWindow : Window
{
    private readonly QuickTranslateViewModel _vm;
    private bool _allowDeactivateClose = true;

    public QuickTranslateWindow(QuickTranslateViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = viewModel;
    }

    public void OpenCenteredNearCursor()
    {
        var pos = ScreenPositionHelper.CalculateCenteredPopupPositionDip(Width);
        Left = pos.X;
        Top = pos.Y;

        _allowDeactivateClose = false;
        Show();
        Activate();
        QuickInputBox.Focus();
        QuickInputBox.SelectAll();

        Dispatcher.BeginInvoke(() => _allowDeactivateClose = true, System.Windows.Threading.DispatcherPriority.Input);
    }

    public void ClosePopup()
    {
        _allowDeactivateClose = false;
        Hide();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            _vm.DismissCommand.Execute(null);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                _vm.PasteCommand.Execute(null);
            else
                _vm.CopyCommand.Execute(null);
        }
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (_allowDeactivateClose && IsVisible)
            Hide();
    }
}
