using System.Windows.Controls;
using Workspace.Interop;

namespace Workspace.Views;

/// <summary>An external app (e.g. CCTV Viewer) running in its own process, its window adopted into this tab.</summary>
public partial class AppTabView : UserControl, IDisposable
{
    private readonly EmbeddedAppHost _host;

    public AppTabView(string name, string exe, string? workingDirectory)
    {
        InitializeComponent();
        _host = new EmbeddedAppHost(exe, workingDirectory);
        _host.StatusChanged += status => StatusText.Text = $"{name} · {status}";
        HostBorder.Child = _host;
    }

    /// <summary>Closes the app cleanly (WM_CLOSE, then kill after 3 s) and tears down the host window.</summary>
    public void Dispose() => _host.Dispose();
}
