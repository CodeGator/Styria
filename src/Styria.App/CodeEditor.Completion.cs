using Styria.Preview;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace Styria.App;

/// <summary>This class offers suggestions in the editor as the user types, or on Ctrl+Space.</summary>
public sealed partial class CodeEditor
{
    private Func<string, int, char?, Task<Suggestions?>>? _suggest;
    private CompletionWindow? _completion;

    /// <summary>This property lists what is being suggested right now.</summary>
    public IReadOnlyList<string> Offered =>
        _completion?.CompletionList.CompletionData.Select(d => d.Text).ToList() ?? [];

    /// <summary>This property is the search for suggestions that is under way or last finished.</summary>
    /// <remarks>When it ends, the suggestions are on offer or there are none.</remarks>
    public Task Completing { get; private set; } = Task.CompletedTask;

    /// <summary>This method sets where suggestions come from, and what characters bring them up.</summary>
    /// <param name="suggest">Given the text, the caret and the character just typed, if any.</param>
    /// <param name="after">What, besides a letter, brings suggestions up when typed.</param>
    public void SuggestWith(Func<string, int, char?, Task<Suggestions?>> suggest, string after)
    {
        _suggest = suggest;
        _editor.TextArea.TextEntering += (_, e) =>
        {
            // Anything that can't be part of a name is the user's own; nothing is put in for them.
            if (e.Text is [var c, ..] && !(char.IsLetterOrDigit(c) || c is '_' or '.' or ':'))
                _completion?.Close();
        };
        _editor.TextArea.TextEntered += (_, e) =>
        {
            if (e.Text is [var c] && _completion is null && (char.IsLetter(c) || after.Contains(c)))
                Begin(c);
        };
        _editor.TextArea.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.Control)
                return;
            _completion?.Close();
            Begin();
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>This method types text at the caret, as the keyboard would.</summary>
    /// <param name="text">The text to type.</param>
    public void Enter(string text) => _editor.TextArea.PerformTextInput(text);

    /// <summary>This method moves the caret to just after some text.</summary>
    /// <param name="after">The text to go after.</param>
    public void MoveTo(string after) => _editor.CaretOffset = Text.IndexOf(after, StringComparison.Ordinal) + after.Length;

    /// <summary>This method takes a suggestion from the list.</summary>
    /// <param name="text">The suggestion to take.</param>
    public void Choose(string text)
    {
        if (_completion is null)
            return;
        _completion.CompletionList.SelectedItem = _completion.CompletionList.CompletionData.First(d => d.Text == text);
        _completion.CompletionList.RequestInsertion(EventArgs.Empty);
    }

    /// <summary>This method looks for suggestions at the caret and offers them, if there are any.</summary>
    /// <param name="trigger">The character just typed, or null if suggestions were asked for.</param>
    public async Task Complete(char? trigger = null)
    {
        if (_suggest is null)
            return;
        var (text, offset) = (Text, _editor.CaretOffset);
        if (await _suggest(text, offset, trigger) is not { } found || _completion is not null)
            return;
        // Typing may have gone on meanwhile; that is fine only if it was more of the same word.
        var now = _editor.CaretOffset;
        if (now < offset || !Text.AsSpan().StartsWith(text.AsSpan(0, offset))
            || !Text[offset..now].All(c => char.IsLetterOrDigit(c) || c == '_'))
            return;
        var typed = Text[found.Start..now];
        // Nothing to show if what is typed starts none of them.
        if (typed.Length > 0 && !found.Items.Any(i => i.Text.Contains(typed, StringComparison.OrdinalIgnoreCase)))
            return;

        var window = new CompletionWindow(_editor.TextArea) { MinWidth = 260 };
        window.StartOffset = found.Start;
        foreach (var item in found.Items)
            window.CompletionList.CompletionData.Add(new Entry(this, item));
        window.Closed += (_, _) =>
        {
            if (_completion == window)
                _completion = null;
        };
        _completion = window;
        window.Show();
        if (typed.Length > 0)
            window.CompletionList.SelectItem(typed);
    }

    /// <summary>This method starts a search for suggestions.</summary>
    /// <param name="trigger">The character just typed, or null if suggestions were asked for.</param>
    /// <remarks>Completing ends once this search, and any begun before it, have ended.</remarks>
    private void Begin(char? trigger = null) => Completing = Task.WhenAll(Completing, Complete(trigger));

    private sealed class Entry(CodeEditor owner, Suggestion suggestion) : ICompletionData
    {
        public IImage? Image => null;

        public string Text => suggestion.Text;

        public object Content => suggestion.Text;

        public object? Description => suggestion.Description;

        public double Priority => 0;

        public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
        {
            var at = completionSegment.Offset;
            textArea.Document.Replace(completionSegment, suggestion.Insert);
            textArea.Caret.Offset = at + suggestion.Insert.Length - suggestion.CaretBack;
            // Into a value or a markup extension: say what can go there.
            if (suggestion.CaretBack > 0)
                Dispatcher.UIThread.Post(() => owner.Begin());
        }
    }
}
