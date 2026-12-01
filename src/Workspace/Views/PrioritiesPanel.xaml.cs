using System.Windows.Controls;
using System.Windows.Input;
using Workspace.ViewModels;

namespace Workspace.Views;

public partial class PrioritiesPanel : UserControl
{
    public PrioritiesPanel() => InitializeComponent();

    private PrioritiesViewModel? Vm => DataContext as PrioritiesViewModel;

    public void FocusInput() => NewBox.Focus();

    private void NewBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is null) return;
        Vm.AddFromInput(asFocus: Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
        e.Handled = true;
    }

    private void List_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is not { Selected: { } item } vm) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var alt = Keyboard.Modifiers == ModifierKeys.Alt;

        switch (key)
        {
            case Key.Space: vm.ToggleDone(item); break;
            case Key.Delete: vm.Archive(item); break;
            case Key.Enter when item.HasLink: vm.OpenLinkCommand.Execute(item); break;
            case Key.Up when alt: vm.Move(item, -1); break;
            case Key.Down when alt: vm.Move(item, +1); break;
            default: return;
        }

        e.Handled = true;
        if (vm.Selected is { } still)
        {
            List.ScrollIntoView(still);
            (List.ItemContainerGenerator.ContainerFromItem(still) as ListBoxItem)?.Focus();
        }
    }
}
