using System.Windows.Controls;
using System.Windows.Input;
using Workspace.ViewModels;

namespace Workspace.Views;

/// <summary>Now Playing as a panel tab: large art, title/artist/album, times, seekable progress and controls.</summary>
public partial class NowPlayingPanel : UserControl
{
    public NowPlayingPanel() => InitializeComponent();

    private void ProgressTrack_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not NowPlayingViewModel { CanSeek: true } vm || ProgressTrack.ActualWidth <= 0) return;
        vm.Seek(e.GetPosition(ProgressTrack).X / ProgressTrack.ActualWidth);
        e.Handled = true;
    }
}
