using System.Collections.ObjectModel;
using System.Windows.Input;
using Workspace.Infrastructure;
using Workspace.Vault;

namespace Workspace.ViewModels;

public sealed class PriorityItemViewModel : ObservableObject
{
    private readonly Action<PriorityItemViewModel> _changed;
    private bool _done;

    public PriorityItemViewModel(PriorityEntry entry, Action<PriorityItemViewModel> changed)
    {
        Kind = entry.Kind;
        Text = entry.Text;
        _done = entry.Done;
        _changed = changed;
    }

    public PriorityKind Kind { get; }
    public string Text { get; }
    public bool IsTask => Kind == PriorityKind.Task;
    public bool IsFocus => Kind == PriorityKind.Focus;
    public string DisplayText => NoteText.DisplayLinks(Text);
    public string? LinkTarget => NoteText.FirstLinkTarget(Text);
    public bool HasLink => LinkTarget is not null;

    public bool Done
    {
        get => _done;
        set
        {
            if (IsTask && Set(ref _done, value)) _changed(this);
        }
    }

    public PriorityEntry ToEntry() => new(Kind, Text, Done);
}

/// <summary>Manual priorities list backed by Workspace/Priorities.md. Separate from Jira on purpose.</summary>
public sealed class PrioritiesViewModel : ObservableObject
{
    private readonly PrioritiesStore _store;
    private readonly Action<string> _status;
    private readonly Action<string> _openLink;
    private PriorityDocument _doc = new();
    private string _newText = "";
    private PriorityItemViewModel? _selected;

    public PrioritiesViewModel(PrioritiesStore store, Action<string> status, Action<string> openLink)
    {
        _store = store;
        _status = status;
        _openLink = openLink;
        ArchiveCommand = new RelayCommand(p => { if (p is PriorityItemViewModel i) Archive(i); });
        OpenLinkCommand = new RelayCommand(p => { if (p is PriorityItemViewModel { LinkTarget: { } t }) _openLink(t); });
        ClearDoneCommand = new RelayCommand(ClearDone);
    }

    public string FilePath => _store.FilePath;
    public ObservableCollection<PriorityItemViewModel> Items { get; } = new();
    public ICommand ArchiveCommand { get; }
    public ICommand OpenLinkCommand { get; }
    public ICommand ClearDoneCommand { get; }

    public string NewText
    {
        get => _newText;
        set => Set(ref _newText, value);
    }

    public PriorityItemViewModel? Selected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    public void Reload()
    {
        try
        {
            _doc = _store.Load();
        }
        catch (IOException ex)
        {
            _status($"Could not read priorities: {ex.Message}");
            return;
        }

        var keep = Selected?.Text;
        Items.Clear();
        foreach (var entry in _doc.Active.Where(e => e.Kind != PriorityKind.Raw))
            Items.Add(new PriorityItemViewModel(entry, _ => Save()));
        Selected = Items.FirstOrDefault(i => i.Text == keep);
    }

    public void AddFromInput(bool asFocus)
    {
        if (Add(NewText, asFocus ? PriorityKind.Focus : PriorityKind.Task)) NewText = "";
    }

    public bool Add(string text, PriorityKind kind)
    {
        text = text.Trim();
        if (text.Length == 0) return false;
        Items.Add(new PriorityItemViewModel(new PriorityEntry(kind, text), _ => Save()));
        Save();
        return true;
    }

    public void ToggleDone(PriorityItemViewModel item)
    {
        if (item.IsTask) item.Done = !item.Done;
    }

    public void Move(PriorityItemViewModel item, int delta)
    {
        var from = Items.IndexOf(item);
        var to = Math.Clamp(from + delta, 0, Items.Count - 1);
        if (from < 0 || from == to) return;
        Items.Move(from, to);
        Save();
    }

    public void Archive(PriorityItemViewModel item)
    {
        _doc.Archive.Insert(0, PriorityMarkdown.FormatArchived(item.ToEntry(), DateOnly.FromDateTime(DateTime.Now)));
        Items.Remove(item);
        Save();
    }

    private void ClearDone()
    {
        var done = Items.Where(i => i.IsTask && i.Done).ToList();
        if (done.Count == 0) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        for (var i = done.Count - 1; i >= 0; i--)
        {
            _doc.Archive.Insert(0, PriorityMarkdown.FormatArchived(done[i].ToEntry(), today));
            Items.Remove(done[i]);
        }
        Save();
    }

    private void Save()
    {
        var raw = _doc.Active.Where(e => e.Kind == PriorityKind.Raw).ToList();
        _doc.Active.Clear();
        _doc.Active.AddRange(Items.Select(i => i.ToEntry()));
        _doc.Active.AddRange(raw);
        try
        {
            _store.Save(_doc);
        }
        catch (IOException ex)
        {
            _status($"Could not save priorities: {ex.Message}");
        }
    }
}
