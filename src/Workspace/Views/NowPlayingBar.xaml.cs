using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workspace.ViewModels;

namespace Workspace.Views;

/// <summary>Header Now Playing group. Right-click lists the players reporting to Windows so one can be picked.</summary>
public partial class NowPlayingBar : UserControl
{
    public NowPlayingBar() => InitializeComponent();

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

    private void ProgressTrack_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (Vm is not { CanSeek: true } vm || ProgressTrack.ActualWidth <= 0) return;
        vm.Seek(e.GetPosition(ProgressTrack).X / ProgressTrack.ActualWidth);
        e.Handled = true;
    }

    private void OnContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (Vm is not { } vm || Group.ContextMenu is not { } menu) return;
        menu.Items.Clear();

        var panel = new MenuItem { Header = "Open on new panel" };
        panel.Click += (_, _) => vm.OpenPanelCommand.Execute(null);
        menu.Items.Add(panel);

        if (vm.HasSession)
        {
            var open = new MenuItem { Header = $"Open {vm.SourceName}" };
            open.Click += (_, _) => vm.OpenSourceCommand.Execute(null);
            menu.Items.Add(open);
        }

        if (vm.Sources.Count < 2) return;
        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "Follow", IsEnabled = false });
        foreach (var source in vm.Sources)
        {
            var item = new MenuItem { Header = source.Name, IsCheckable = true, IsChecked = source.IsSelected };
            var id = source.Id;
            item.Click += (_, _) => vm.SelectSource(id);
            menu.Items.Add(item);
        }
    }
}
