namespace Workspace.Vault;

public sealed class PrioritiesStore
{
    public PrioritiesStore(string workspaceRoot) => FilePath = Path.Combine(workspaceRoot, "Priorities.md");

    public string FilePath { get; }

    public PriorityDocument Load() =>
        File.Exists(FilePath) ? PriorityMarkdown.Parse(VaultFiles.Read(FilePath)) : new PriorityDocument();

    public void Save(PriorityDocument doc) => VaultFiles.Write(FilePath, PriorityMarkdown.Serialize(doc));
}
