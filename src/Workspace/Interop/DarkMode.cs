using System.Runtime.InteropServices;

namespace Workspace.Interop;

/// <summary>
/// Windows' dark mode for classic Win32 controls is opt-in per process. Explorer opts itself in; other apps don't
/// by default, so the embedded Explorer view, folder pickers and message boxes stay light even when Windows is dark.
/// This uses uxtheme's SetPreferredAppMode (ordinal 135, Windows 10 1903+). It isn't a documented API, but it's
/// widely used (Notepad++, many editors) and is how Explorer does it. Failures are ignored, leaving things light.
/// </summary>
internal static class DarkMode
{
    private const int AllowDark = 1; // follow the Windows "app mode" setting (dark when Windows is dark)

    /// <summary>Call once at startup, before any window is created.</summary>
    public static void FollowWindowsSetting()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18362)) return;
        try
        {
            SetPreferredAppMode(AllowDark);
            FlushMenuThemes();
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            // Not available on this build: native controls stay light.
        }
    }

    [DllImport("uxtheme.dll", EntryPoint = "#135")]
    private static extern int SetPreferredAppMode(int mode);

    [DllImport("uxtheme.dll", EntryPoint = "#136")]
    private static extern void FlushMenuThemes();
}
