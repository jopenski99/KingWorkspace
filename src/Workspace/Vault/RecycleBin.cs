using Microsoft.VisualBasic.FileIO;

namespace Workspace.Vault;

/// <summary>Deletes through the Windows Recycle Bin so removals can be undone from Explorer.</summary>
public static class RecycleBin
{
    public static void Send(string path, bool isDirectory)
    {
        if (isDirectory)
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        else
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }
}
