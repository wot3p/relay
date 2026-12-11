using System.Windows.Controls;
using System.Windows.Input;
using Relay.App.ViewModels;

namespace Relay.App.Views;

public partial class TranslatorView : UserControl
{
    public TranslatorView()
    {
        InitializeComponent();
    }

    private void OriginalTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            if (DataContext is MainViewModel vm && vm.TranslateWorkspaceCommand.CanExecute(null))
                vm.TranslateWorkspaceCommand.Execute(null);
        }
    }
}
