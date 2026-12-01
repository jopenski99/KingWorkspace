using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Workspace.ViewModels;

namespace Workspace.Views;

public partial class NoteEditorView : UserControl
{
    public NoteEditorView() => InitializeComponent();

    private NoteEditorViewModel? Vm => DataContext as NoteEditorViewModel;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Editor.Focus();
        Editor.CaretIndex = Editor.Text.Length;
        Editor.ScrollToEnd();
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || Vm is null) return;
        if (e.Key == Key.T) Vm.LineToTask(Editor.CaretIndex);
        else if (e.Key == Key.S) Vm.SaveNow();
        else return;
        e.Handled = true;
    }

    private void AssistantSummarize_Click(object sender, RoutedEventArgs e) => Vm?.SummarizeWithAssistant();

    private void AssistantPriorities_Click(object sender, RoutedEventArgs e) => Vm?.UpdatePrioritiesWithAssistant();

    private void LineToTask_Click(object sender, RoutedEventArgs e)
    {
        Vm?.LineToTask(Editor.CaretIndex);
        Editor.Focus();
    }
}
