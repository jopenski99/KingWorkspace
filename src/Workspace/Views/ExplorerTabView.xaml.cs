using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workspace.Interop;

namespace Workspace.Views;

/// <summary>Explorer inside the main stage: a small WPF toolbar over Windows' own Explorer view.</summary>
public partial class ExplorerTabView : UserControl, IDisposable
{
    private readonly ExplorerBrowserHost _host;

    public ExplorerTabView(string? initialPath)
    {
        InitializeComponent();
        _host = new ExplorerBrowserHost(initialPath);
        _host.Navigated += path => PathBox.Text = path;
        HostBorder.Child = _host;
    }

    private void Back_Click(object sender, RoutedEventArgs e) => _host.GoBack();
    private void Forward_Click(object sender, RoutedEventArgs e) => _host.GoForward();
    private void Up_Click(object sender, RoutedEventArgs e) => _host.GoUp();

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var path = Environment.ExpandEnvironmentVariables(PathBox.Text.Trim().Trim('"'));
        if (Directory.Exists(path)) _host.Navigate(path);
        else PathBox.Text = _host.CurrentPath ?? "";
        e.Handled = true;
    }

    private void OpenExternal_Click(object sender, RoutedEventArgs e)
    {
        var path = _host.CurrentPath;
        var args = path is not null && Directory.Exists(path) ? $"\"{path}\"" : "";
        Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = false })?.Dispose();
    }

    public void Dispose() => _host.Dispose();
}
