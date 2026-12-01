using System.Windows.Threading;
using Workspace.Infrastructure;
using Workspace.Vault;

namespace Workspace.ViewModels;

/// <summary>Full note opened on the main stage. Plain Markdown, auto-saved shortly after typing stops.</summary>
public sealed class NoteEditorViewModel : ObservableObject
{
    private readonly DispatcherTimer _saveTimer;
    private readonly PrioritiesViewModel _priorities;
    private readonly Action<string> _status;
    private string _text;
    private bool _dirty;
    private string _state = "Saved";

    private readonly string _relativePath;
    private readonly Action<string?>? _askAssistant;

    public NoteEditorViewModel(string filePath, string title, string subtitle, PrioritiesViewModel priorities, Action<string> status,
        string? relativePath = null, Action<string?>? askAssistant = null)
    {
        _relativePath = relativePath ?? Path.GetFileName(filePath);
        _askAssistant = askAssistant;
        FilePath = filePath;
        Title = title;
        Subtitle = subtitle;
        _priorities = priorities;
        _status = status;
        _text = File.Exists(filePath) ? VaultFiles.Read(filePath) : "";
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _saveTimer.Tick += (_, _) => SaveNow();
    }

    public string FilePath { get; }
    public string Title { get; }
    public string Subtitle { get; }

    public string State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    public string Text
    {
        get => _text;
        set
        {
            if (!Set(ref _text, value)) return;
            _dirty = true;
            State = "Editing…";
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        if (!_dirty) return;
        try
        {
            VaultFiles.Write(FilePath, _text);
            _dirty = false;
            State = "Saved";
        }
        catch (IOException ex)
        {
            State = "Save failed";
            _status($"Could not save note: {ex.Message}");
        }
    }

    /// <summary>Drops pending edits without writing; used when the file is being deleted.</summary>
    public void Discard()
    {
        _saveTimer.Stop();
        _dirty = false;
    }

    /// <summary>Applies a capture (append or section insert) to the open text and saves immediately.</summary>
    public void Apply(Func<string, string> transform)
    {
        Text = transform(_text.Replace("\r\n", "\n"));
        SaveNow();
    }

    public void OnExternalChange()
    {
        if (_dirty)
        {
            State = "Changed on disk; your next save wins";
            return;
        }

        try
        {
            if (!File.Exists(FilePath)) return;
            _text = VaultFiles.Read(FilePath);
            OnPropertyChanged(nameof(Text));
        }
        catch (IOException)
        {
            // File is mid-write elsewhere; the next change event will retry.
        }
    }

    public bool HasAssistant => _askAssistant is not null;

    /// <summary>note.summarize: saves, then asks the assistant to write this note's ## Summary.</summary>
    public void SummarizeWithAssistant() => Ask(Assistant.AssistantPrompts.SummarizeNote(_relativePath));

    /// <summary>note.toPriorities: saves, then asks the assistant to update Priorities.md from this note.</summary>
    public void UpdatePrioritiesWithAssistant() => Ask(Assistant.AssistantPrompts.UpdatePriorities(_relativePath));

    private void Ask(string prompt)
    {
        if (_askAssistant is null) return;
        SaveNow(); // the assistant reads the file, so it must see what is on screen
        _askAssistant(prompt);
    }

    /// <summary>note.toTask: turns the caret line into a priority task linked back to this note.</summary>
    public void LineToTask(int caretIndex)
    {
        var task = NoteText.ToTaskText(NoteText.LineAt(_text, caretIndex));
        if (task is null)
        {
            _status("Caret line is empty");
            return;
        }

        var stem = Path.GetFileNameWithoutExtension(FilePath);
        if (_priorities.Add($"{task} ([[{stem}]])", PriorityKind.Task)) _status($"Added to priorities: {task}");
    }
}
