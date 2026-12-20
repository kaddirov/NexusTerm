using System.Windows.Controls;

namespace NexusTerm.Presentation.Views;

public partial class CommandPaletteView : System.Windows.Controls.UserControl
{
    public CommandPaletteView()
    {
        InitializeComponent();
        IsVisibleChanged += (s, e) =>
        {
            if ((bool)e.NewValue)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    SearchInput.Focus();
                }), System.Windows.Threading.DispatcherPriority.Input);
            }
        };

        ResultsList.SelectionChanged += (s, e) =>
        {
            if (ResultsList.SelectedItem != null)
            {
                ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            }
        };
    }
}
