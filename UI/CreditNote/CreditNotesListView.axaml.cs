using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;

namespace InvoicePro.UI.CreditNote;

public partial class CreditNotesListView : UserControl
{
    public CreditNotesListView()
    {
        InitializeComponent();
        this.DataContextChanged += (_, __) => HookViewModel(this.DataContext as CreditNotesListViewModel);
        if (this.DataContext is CreditNotesListViewModel vm) HookViewModel(vm);
    }

    private void HookViewModel(CreditNotesListViewModel? vm)
    {
        if (vm == null) return;

        vm.ConfirmAsync = async (title, message) =>
        {
            var dialog = new Window
            {
                Title = title,
                Width = 380,
                Height = 160,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false,
                Content = new StackPanel
                {
                    Margin = new Thickness(20),
                    Spacing = 16,
                    Children =
                    {
                        new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                        new StackPanel
                        {
                            Orientation = Avalonia.Layout.Orientation.Horizontal,
                            Spacing = 8,
                            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                            Children =
                            {
                                new Button { Content = "Yes", Tag = true  },
                                new Button { Content = "No",  Tag = false }
                            }
                        }
                    }
                }
            };

            var tcs = new TaskCompletionSource<bool>();
            foreach (var btn in ((StackPanel)((StackPanel)dialog.Content!).Children[1]).Children)
            {
                if (btn is Button b)
                    b.Click += (_, __) => { tcs.TrySetResult((bool)b.Tag!); dialog.Close(); };
            }

            var owner = this.VisualRoot as Window;
            if (owner != null)
                await dialog.ShowDialog(owner);
            else
                dialog.Show();

            return await tcs.Task;
        };
    }
}
