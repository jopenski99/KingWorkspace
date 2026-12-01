using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workspace.Interop;
using Workspace.Layout;
using Workspace.Settings;
using Workspace.ViewModels;

namespace Workspace;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly MainViewModel _vm;

    public MainWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        _vm = new MainViewModel(settings, Dispatcher);
        DataContext = _vm;

        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, workArea.Width * 0.95);
        Height = Math.Min(Height, workArea.Height * 0.95);
        if (settings.Maximized) WindowState = WindowState.Maximized;

        InitializeTiles();
        ApplyComponentColors();

        SourceInitialized += (_, _) =>
        {
            var kind = Enum.TryParse<BackdropKind>(settings.Backdrop, ignoreCase: true, out var k) ? k : BackdropKind.Mica;
            WindowBackdrop.TryApply(this, kind);
        };
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        StateChanged += (_, _) => _vm.NowPlaying.SetActive(WindowState != WindowState.Minimized);
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var ctrl = mods == ModifierKeys.Control;

        if (key == Key.Escape && CancelDrag()) { }
        else if (key == Key.Escape && _renaming is not null) CancelRename();
        else if (ctrl && key == Key.D1) PrioritiesView.FocusInput();
        else if (ctrl && key == Key.D2) NotesView.FocusCapture();
        else if (ctrl && key == Key.D3) _vm.AskAssistant(null);
        else if (ctrl && key == Key.N) NotesView.FocusNewSession();
        else if (ctrl && key == Key.Oem3) FocusLatestApp();
        else if (mods == ModifierKeys.Alt && key is >= Key.D1 and <= Key.D9) SwitchLayout(key - Key.D1);
        else if (mods == (ModifierKeys.Alt | ModifierKeys.Shift) && ToDirection(key) is { } direction) SwapFocusedTile(direction);
        else if (key == Key.Escape && _vm.Stage is NoteEditorViewModel) _vm.GoHomeCommand.Execute(null);
        else return;
        e.Handled = true;
    }

    private static Direction? ToDirection(Key key) => key switch
    {
        Key.Left => Direction.Left,
        Key.Right => Direction.Right,
        Key.Up => Direction.Up,
        Key.Down => Direction.Down,
        _ => null,
    };

    /// <summary>
    /// Right-click on a top-bar or dock button. Built from the slot each time instead of XAML bindings, which
    /// resolved to hidden for the CCTV button inside the ContextMenu's separate tree.
    /// </summary>
    private void AppSlot_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AppSlotViewModel slot, ContextMenu: { } menu })
        {
            e.Handled = true;
            return;
        }
        menu.Items.Clear();
        foreach (var (header, action) in SlotMenu(slot))
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    private IEnumerable<(string Header, Action Action)> SlotMenu(AppSlotViewModel slot)
    {
        yield return ("Open", () => _vm.AppCommand.Execute(slot));
        if (slot.IsEmbedded)
        {
            yield return ("Open on new panel", () => OpenSlotOnNewPanel(slot));
            yield return ("Open in separate window", () => _vm.OpenExternalCommand.Execute(slot));
        }
        if (slot.CanSetDirectory) yield return ("Set default directory…", () => SetSlotDirectory(slot));
    }

    /// <summary>Right-click → Set default directory: the folder cmd (or another console app) opens in.</summary>
    private void SetSlotDirectory(AppSlotViewModel slot)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = $"Default directory for {slot.Name}" };
        if (!string.IsNullOrWhiteSpace(slot.WorkingDirectory) && Directory.Exists(slot.WorkingDirectory))
            dialog.InitialDirectory = slot.WorkingDirectory;
        if (dialog.ShowDialog(this) != true) return;

        slot.WorkingDirectory = dialog.FolderName;
        SettingsStore.Save(_settings);
        _vm.ShowStatus($"{slot.Name} now opens in {dialog.FolderName}");
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _vm.Shutdown();
        SaveLayouts();
        CloseAllApps();
        _settings.Maximized = WindowState == WindowState.Maximized;
        _settings.LastProject = _vm.Notes.SelectedProject?.Name ?? _settings.LastProject;
        SettingsStore.Save(_settings);
    }
}
