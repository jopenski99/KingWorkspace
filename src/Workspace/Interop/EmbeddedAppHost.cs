using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Workspace.Interop;

/// <summary>
/// Starts a desktop app and adopts its main window into a WPF panel (strips the frame, makes it a child window).
/// Works for apps that tolerate re-parenting (e.g. the CCTV Viewer); the app still runs in its own process.
/// </summary>
internal sealed class EmbeddedAppHost : HwndHost
{
    private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(25);

    private readonly string _exe;
    private readonly string? _workingDirectory;
    private readonly DispatcherTimer _poll;
    private Process? _process;
    private IntPtr _container;
    private IntPtr _child;
    private NativeWindows.Rect _frame; // the app's frame thickness per side, hidden outside the container
    private DateTime _startedAt;

    public EmbeddedAppHost(string exe, string? workingDirectory)
    {
        _exe = exe;
        _workingDirectory = workingDirectory;
        _poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _poll.Tick += (_, _) => TryAdopt();
    }

    /// <summary>Human-readable state: starting, running, exited, failed.</summary>
    public event Action<string>? StatusChanged;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _container = NativeWindows.CreateContainer(hwndParent.Handle);
        // Start after WPF finishes building the window (dispatcher processing is suspended in here).
        Dispatcher.BeginInvoke(Start, DispatcherPriority.Loaded);
        return new HandleRef(this, _container);
    }

    private void Start()
    {
        if (_container == IntPtr.Zero || _process is not null) return;
        try
        {
            _process = Process.Start(new ProcessStartInfo(_exe)
            {
                UseShellExecute = false,
                WorkingDirectory = _workingDirectory ?? Path.GetDirectoryName(_exe)!,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            StatusChanged?.Invoke($"Could not start: {ex.Message}");
            return;
        }

        if (_process is null) return;
        _process.EnableRaisingEvents = true;
        _process.Exited += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            _child = IntPtr.Zero;
            _poll.Stop();
            StatusChanged?.Invoke("Exited. Close this tab or click the dock button again.");
        });

        _startedAt = DateTime.UtcNow;
        StatusChanged?.Invoke("Starting…");
        _poll.Start();
    }

    private void TryAdopt()
    {
        if (_process is null || _process.HasExited) { _poll.Stop(); return; }
        if (DateTime.UtcNow - _startedAt > WindowTimeout)
        {
            _poll.Stop();
            StatusChanged?.Invoke("Its window never appeared, so it could not be embedded.");
            return;
        }

        var window = NativeWindows.FindMainWindow(_process.Id);
        if (window == IntPtr.Zero) return;

        _poll.Stop();
        _child = window;

        // Keep the app's own frame: frameworks like Qt cache their frame size, and stripping the caption makes
        // them lay out smaller than the window. Instead the frame is pushed just outside the container
        // (which clips it), so only the client area shows. Only WS_POPUP → WS_CHILD changes.
        var style = (long)NativeWindows.GetWindowLongPtr(_child, NativeWindows.GwlStyle);
        style &= ~NativeWindows.WsPopup;
        style |= NativeWindows.WsChild | NativeWindows.WsVisible;
        NativeWindows.SetWindowLongPtr(_child, NativeWindows.GwlStyle, new IntPtr(style));

        var ex = (long)NativeWindows.GetWindowLongPtr(_child, NativeWindows.GwlExStyle);
        ex &= ~NativeWindows.WsExAppWindow;
        NativeWindows.SetWindowLongPtr(_child, NativeWindows.GwlExStyle, new IntPtr(ex));

        NativeWindows.SetParent(_child, _container);
        _frame = NativeWindows.FrameMargins(_child);
        FitChild(NativeWindows.SwpFrameChanged | NativeWindows.SwpShowWindow);
        StatusChanged?.Invoke("Running inside King Workspace");

        // Some apps (Qt) re-apply their own geometry right after being re-parented; fit again once they settle.
        foreach (var delay in new[] { 300, 1000, 2500 })
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (_child == IntPtr.Zero) return;
                _frame = NativeWindows.FrameMargins(_child);
                FitChild(0);
            };
            timer.Start();
        }
    }

    protected override void OnWindowPositionChanged(System.Windows.Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        FitChild(0);
    }

    private void FitChild(uint extraFlags)
    {
        if (_child == IntPtr.Zero || !NativeWindows.IsWindow(_child)) return;
        var (w, h) = NativeWindows.ClientSize(_container);
        var f = _frame;
        NativeWindows.SetWindowPos(_child, IntPtr.Zero, -f.Left, -f.Top, w + f.Left + f.Right, h + f.Top + f.Bottom,
            NativeWindows.SwpNoZOrder | extraFlags);
    }

    /// <summary>Asks the app to close (so it can shut down cleanly), then kills it if it doesn't within 3 seconds.</summary>
    public void CloseApp()
    {
        _poll.Stop();
        if (_process is null) return;
        try
        {
            if (_process.HasExited) return;
            if (_child != IntPtr.Zero && NativeWindows.IsWindow(_child))
            {
                NativeWindows.SetParent(_child, IntPtr.Zero); // detach first so our window teardown can't take it down mid-close
                NativeWindows.PostMessage(_child, NativeWindows.WmClose, IntPtr.Zero, IntPtr.Zero);
            }
            else
            {
                _process.CloseMainWindow();
            }
            if (!_process.WaitForExit(3000)) _process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
        finally
        {
            _child = IntPtr.Zero;
        }
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        CloseApp();
        _process?.Dispose();
        NativeWindows.DestroyWindow(hwnd.Handle);
        _container = IntPtr.Zero;
    }
}
