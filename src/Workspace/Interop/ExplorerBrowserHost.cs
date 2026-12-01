using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace Workspace.Interop;

/// <summary>
/// Hosts Windows' own Explorer file view (the ExplorerBrowser COM object, the supported way to embed Explorer)
/// in a WPF panel: real file list, navigation pane, context menus, drag-drop, rename.
/// </summary>
internal sealed class ExplorerBrowserHost : HwndHost
{
    private static readonly Guid ClsidExplorerBrowser = new("71F96385-DDD6-48D3-A0C1-AE06E8B055FB");
    private static readonly Guid FolderIdComputer = new("0AC0837C-BBF8-452A-850D-79D08E667CA7");

    private const uint FvmDetails = 4;
    private const uint FwfNoWebView = 0x00010000;
    private const uint EboShowFrames = 0x2;   // navigation pane
    private const uint EboNoBorder = 0x40;
    private const uint SbspAbsolute = 0x0000;
    private const uint SbspParent = 0x2000;
    private const uint SbspNavigateBack = 0x4000;
    private const uint SbspNavigateForward = 0x8000;
    private const uint SigdnDesktopAbsoluteParsing = 0x80028000;
    private const uint SigdnNormalDisplay = 0x00000000;

    private readonly string? _initialPath;
    private IExplorerBrowser? _browser;
    private BrowserEvents? _events;
    private uint _cookie;
    private IntPtr _container;

    public ExplorerBrowserHost(string? initialPath) => _initialPath = initialPath;

    /// <summary>Raised with the folder path (or display name for virtual folders) after each navigation.</summary>
    public event Action<string>? Navigated;

    public string? CurrentPath { get; private set; }

    public void Navigate(string? path)
    {
        if (_browser is null) return;
        var pidl = IntPtr.Zero;
        try
        {
            var hr = !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)
                ? SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _)
                : SHGetKnownFolderIDList(FolderIdComputer, 0, IntPtr.Zero, out pidl);
            if (hr == 0 && pidl != IntPtr.Zero) _browser.BrowseToIDList(pidl, SbspAbsolute);
        }
        finally
        {
            if (pidl != IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
        }
    }

    public void GoBack() => _browser?.BrowseToIDList(IntPtr.Zero, SbspNavigateBack);
    public void GoForward() => _browser?.BrowseToIDList(IntPtr.Zero, SbspNavigateForward);
    public void GoUp() => _browser?.BrowseToIDList(IntPtr.Zero, SbspParent);

    /// <summary>
    /// Only creates the container here. BuildWindowCore runs while WPF has dispatcher processing suspended,
    /// and the Explorer COM object pumps messages while it starts, which WPF rejects
    /// ("Dispatcher processing has been suspended"). The browser is created right after, once WPF is idle.
    /// </summary>
    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _container = NativeWindows.CreateContainer(hwndParent.Handle);
        Dispatcher.BeginInvoke(InitializeBrowser, System.Windows.Threading.DispatcherPriority.Loaded);
        return new HandleRef(this, _container);
    }

    private void InitializeBrowser()
    {
        if (_container == IntPtr.Zero || _browser is not null) return;

        _browser = (IExplorerBrowser)Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidExplorerBrowser)!)!;
        _browser.SetOptions(EboShowFrames | EboNoBorder);
        var (w, h) = NativeWindows.ClientSize(_container);
        var rect = new NativeWindows.Rect(0, 0, Math.Max(w, 1), Math.Max(h, 1));
        var settings = new FolderSettings { ViewMode = FvmDetails, Flags = FwfNoWebView };
        _browser.Initialize(_container, ref rect, ref settings);

        _events = new BrowserEvents(this);
        _browser.Advise(_events, out _cookie);
        Navigate(_initialPath);
    }

    protected override void OnWindowPositionChanged(System.Windows.Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);
        if (_browser is null || _container == IntPtr.Zero) return;
        var (w, h) = NativeWindows.ClientSize(_container);
        _browser.SetRect(IntPtr.Zero, new NativeWindows.Rect(0, 0, w, h));
    }

    /// <summary>Lets the Explorer view handle its own keys (F2 rename, Del, arrows, Ctrl+C) when it has focus.</summary>
    protected override bool TranslateAcceleratorCore(ref MSG msg, ModifierKeys modifiers)
    {
        if (_browser is IInputObject input && input.HasFocusIO() == 0 && input.TranslateAcceleratorIO(ref msg) == 0) return true;
        return base.TranslateAcceleratorCore(ref msg, modifiers);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        if (_browser is not null)
        {
            try
            {
                if (_cookie != 0) _browser.Unadvise(_cookie);
                _browser.Destroy();
            }
            catch (COMException)
            {
                // Already torn down.
            }
            Marshal.ReleaseComObject(_browser);
            _browser = null;
        }
        NativeWindows.DestroyWindow(hwnd.Handle);
        _container = IntPtr.Zero;
    }

    private void OnNavigated(IntPtr pidl)
    {
        var path = NameOf(pidl, SigdnDesktopAbsoluteParsing);
        if (path is null || path.StartsWith("::", StringComparison.Ordinal)) path = NameOf(pidl, SigdnNormalDisplay) ?? path;
        CurrentPath = path;
        if (path is not null) Navigated?.Invoke(path);
    }

    private static string? NameOf(IntPtr pidl, uint sigdn)
    {
        if (SHGetNameFromIDList(pidl, sigdn, out var name) != 0 || name == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(name); }
        finally { Marshal.FreeCoTaskMem(name); }
    }

    // --- COM ---------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct FolderSettings
    {
        public uint ViewMode;
        public uint Flags;
    }

    [ComImport, Guid("DFD3B6B5-C10C-4BE9-85F6-A66969F402F6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IExplorerBrowser
    {
        void Initialize(IntPtr hwndParent, ref NativeWindows.Rect prc, ref FolderSettings pfs);
        void Destroy();
        void SetRect(IntPtr phdwp, NativeWindows.Rect rcBrowser);
        void SetPropertyBag([MarshalAs(UnmanagedType.LPWStr)] string pszPropertyBag);
        void SetEmptyText([MarshalAs(UnmanagedType.LPWStr)] string pszEmptyText);
        void SetFolderSettings(ref FolderSettings pfs);
        void Advise([MarshalAs(UnmanagedType.Interface)] IExplorerBrowserEvents psbe, out uint pdwCookie);
        void Unadvise(uint dwCookie);
        void SetOptions(uint dwFlag);
        void GetOptions(out uint pdwFlag);
        void BrowseToIDList(IntPtr pidl, uint uFlags);
        void BrowseToObject([MarshalAs(UnmanagedType.IUnknown)] object punk, uint uFlags);
        void FillFromObject([MarshalAs(UnmanagedType.IUnknown)] object punk, int dwFlags);
        void RemoveAll();
        void GetCurrentView(ref Guid riid, out IntPtr ppv);
    }

    [ComImport, Guid("361BBDC7-E6EE-4E13-BE58-58E2240C810F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IExplorerBrowserEvents
    {
        [PreserveSig] int OnNavigationPending(IntPtr pidlFolder);
        [PreserveSig] int OnViewCreated([MarshalAs(UnmanagedType.IUnknown)] object psv);
        [PreserveSig] int OnNavigationComplete(IntPtr pidlFolder);
        [PreserveSig] int OnNavigationFailed(IntPtr pidlFolder);
    }

    [ComImport, Guid("68284FAA-6A48-11D0-8C78-00C04FD918B4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IInputObject
    {
        [PreserveSig] int UIActivateIO([MarshalAs(UnmanagedType.Bool)] bool fActivate, ref MSG pMsg);
        [PreserveSig] int HasFocusIO();
        [PreserveSig] int TranslateAcceleratorIO(ref MSG pMsg);
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class BrowserEvents(ExplorerBrowserHost owner) : IExplorerBrowserEvents
    {
        public int OnNavigationPending(IntPtr pidlFolder) => 0;
        public int OnViewCreated(object psv) => 0;
        public int OnNavigationComplete(IntPtr pidlFolder)
        {
            owner.OnNavigated(pidlFolder);
            return 0;
        }
        public int OnNavigationFailed(IntPtr pidlFolder) => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindingContext, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderIDList([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr pidl);

    [DllImport("shell32.dll")]
    private static extern int SHGetNameFromIDList(IntPtr pidl, uint sigdnName, out IntPtr name);
}
