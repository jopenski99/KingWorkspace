using System.Windows;
using Workspace.Interop;

namespace Workspace.Views;

/// <summary>settings.window: folders, background, terminal colors and per-component colors (see SettingsViewModel).</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        // Dark title bar and the solid theme background; no Mica here, so the many color boxes stay readable.
        SourceInitialized += (_, _) => WindowBackdrop.TryApply(this, BackdropKind.None);
    }
}
