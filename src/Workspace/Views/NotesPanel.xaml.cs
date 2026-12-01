using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Workspace.Vault;
using Workspace.ViewModels;

namespace Workspace.Views;

public partial class NotesPanel : UserControl
{
    public NotesPanel() => InitializeComponent();

    private NotesViewModel? Vm => DataContext as NotesViewModel;

    public void FocusCapture() => CaptureBox.Focus();

    public void FocusNewSession() => NewSessionBox.Focus();

    private void AddProject_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        Vm.IsAddingProject = true;
        Dispatcher.BeginInvoke(() => NewProjectBox.Focus(), DispatcherPriority.Input);
    }

    private void NewProjectBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is null) return;
        if (e.Key == Key.Enter) Vm.AddProject();
        else if (e.Key == Key.Escape) { Vm.NewProjectName = ""; Vm.IsAddingProject = false; }
        else return;
        e.Handled = true;
    }

    private void NewSessionBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Vm is null) return;
        Vm.CreateSession();
        e.Handled = true;
    }

    /// <summary>Enter saves; Shift+Enter falls through to the TextBox (AcceptsReturn) as a new line; Ctrl+M toggles mode.</summary>
    private void CaptureBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is null) return;
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) Vm.Capture();
        else if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.Control) Vm.IsSummaryMode = !Vm.IsSummaryMode;
        else return;
        e.Handled = true;
    }

    private void SessionList_KeyDown(object sender, KeyEventArgs e)
    {
        if (Vm?.SelectedSession is not { } s) return;
        if (e.Key == Key.Enter) Vm.OpenSessionCommand.Execute(s);
        else if (e.Key == Key.Delete) ConfirmDeleteSession(s);
        else return;
        e.Handled = true;
    }

    private void OpenSession_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SessionInfo s) Vm?.OpenSessionCommand.Execute(s);
    }

    private void DeleteSession_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is SessionInfo s) ConfirmDeleteSession(s);
    }

    private void RemoveProject_Click(object sender, RoutedEventArgs e)
    {
        if (Vm is null || (sender as FrameworkElement)?.DataContext is not ProjectInfo p) return;
        var count = Vm.CountSessions(p);
        var sessions = count == 1 ? "1 session" : $"{count} sessions";
        if (Confirm($"Remove project \"{p.Name}\" and its {sessions}?\n\nThe whole folder goes to the Recycle Bin, so you can restore it from there.",
                "Remove project"))
            Vm.DeleteProject(p);
        SessionList.Focus();
    }

    private void ConfirmDeleteSession(SessionInfo s)
    {
        if (Vm is null) return;
        if (Confirm($"Delete session \"{s.Title}\" ({s.WhenText})?\n\nThe file goes to the Recycle Bin and its link is removed from the {s.Project} index.",
                "Delete session"))
            Vm.DeleteSession(s);
        SessionList.Focus();
    }

    private bool Confirm(string message, string title) =>
        MessageBox.Show(Window.GetWindow(this)!, message, title, MessageBoxButton.OKCancel, MessageBoxImage.Warning,
            MessageBoxResult.Cancel) == MessageBoxResult.OK;

    private void SessionList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.SelectedSession is { } s) Vm.OpenSessionCommand.Execute(s);
    }

    private void SessionList_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeight > 0 && e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 4) Vm?.LoadMore();
    }
}
