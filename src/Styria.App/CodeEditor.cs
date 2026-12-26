using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using System.Globalization;

namespace Styria.App;

/// <summary>This record describes an error to mark in the editor.</summary>
/// <param name="Line">The line, from 1.</param>
/// <param name="Column">The column, from 1.</param>
/// <param name="Message">What is wrong.</param>
public sealed record EditorError(int Line, int Column, string Message);

/// <summary>This class is a source editor that marks errors on their lines.</summary>
/// <remarks>It can also light up a stretch of text.</remarks>
public sealed partial class CodeEditor : Border, IBackgroundRenderer
{
    private static readonly IBrush Lit = new SolidColorBrush(Colors.DodgerBlue, 0.22);
    private static readonly IBrush Wrong = new SolidColorBrush(Colors.Red, 0.12);
    private static readonly IBrush Under = new SolidColorBrush(Color.Parse("#FFE4E4"));
    private static readonly IBrush Message = new SolidColorBrush(Color.Parse("#B00020"));
    private static readonly Pen Squiggle = new(Brushes.Red, 1);

    private readonly TextEditor _editor = new()
    {
        FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"),
        FontSize = 13,
        ShowLineNumbers = true,
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
    };
    private readonly MessageLayer _messages;
    private (int Start, int End) _lit;
    private bool _setting;

    /// <summary>This event is raised when the caret moves.</summary>
    public event Action? CaretMoved;

    /// <summary>This property gets where the caret is, counting from one.</summary>
    public (int Line, int Column) Caret => (_editor.TextArea.Caret.Line, _editor.TextArea.Caret.Column);

    /// <summary>This event is raised when the user changes the text.</summary>
    public event Action? Edited;

    /// <summary>This event is raised when a position in the text is clicked.</summary>
    public event Action<int>? Clicked;

    /// <summary>This property gets the text being edited.</summary>
    public string Text => _editor.Document.Text;

    /// <summary>This property gets the errors now marked.</summary>
    public IReadOnlyList<EditorError> Errors { get; private set; } = [];

    /// <summary>This property gets the text that is lit up.</summary>
    public string Highlighted => _editor.Document.GetText(_lit.Start, _lit.End - _lit.Start);

    KnownLayer IBackgroundRenderer.Layer => KnownLayer.Selection;

    /// <summary>This constructor creates an editor.</summary>
    /// <param name="language">The name of a highlighting definition, such as XML or C#.</param>
    /// <param name="indent">The number of spaces in a level of indentation.</param>
    public CodeEditor(string language, int indent)
    {
        BorderBrush = Brushes.LightGray;
        BorderThickness = new Thickness(0, 1, 0, 0);
        _editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition(language);
        _editor.Options.ConvertTabsToSpaces = true;
        _editor.Options.IndentationSize = indent;
        _editor.TextArea.TextView.BackgroundRenderers.Add(this);
        _editor.TextArea.Caret.PositionChanged += (_, _) => CaretMoved?.Invoke();
        _editor.TextChanged += (_, _) =>
        {
            if (!_setting)
                Edited?.Invoke();
        };
        _editor.TextArea.TextView.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            // A drag is for selecting text; only a click picks an element.
            if (_editor.SelectionLength == 0)
                Clicked?.Invoke(_editor.CaretOffset);
        }, handledEventsToo: true);
        _messages = new MessageLayer(this);
        var view = _editor.TextArea.TextView;
        view.PointerMoved += (_, e) => ShowTip(e.GetPosition(view));
        view.VisualLinesChanged += (_, _) => _messages.InvalidateVisual();
        view.ScrollOffsetChanged += (_, _) => _messages.InvalidateVisual();
        Child = new Panel { Children = { _editor, _messages } };
    }

    /// <summary>This method puts the caret at a line and column, and brings it into view.</summary>
    /// <param name="line">The line, from 1.</param>
    /// <param name="column">The column, from 1.</param>
    public void GoTo(int line, int column)
    {
        var at = Math.Clamp(line, 1, _editor.Document.LineCount);
        var found = _editor.Document.GetLineByNumber(at);
        _editor.CaretOffset = found.Offset + Math.Clamp(column - 1, 0, found.Length);
        // The editor may only just have been shown, and has to be laid out before it can scroll.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _editor.ScrollTo(at, column);
            _editor.TextArea.Focus();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>This method replaces the text, changing only the part that differs.</summary>
    /// <param name="fresh">A different file: nothing of the old one is to be undone back to.</param>
    /// <param name="text">The text to show.</param>
    /// <remarks>
    /// That way the caret, the scrolling, and the editor's own undo survive a change made by the
    /// designer.
    /// </remarks>
    public void SetText(string text, bool fresh = false)
    {
        var old = _editor.Document.Text;
        if (old != text)
        {
            var head = 0;
            while (head < old.Length && head < text.Length && old[head] == text[head])
                head++;
            var tail = 0;
            while (tail < old.Length - head && tail < text.Length - head && old[^(tail + 1)] == text[^(tail + 1)])
                tail++;
            _setting = true;
            _lit = default;
            _editor.Document.Replace(head, old.Length - head - tail, text[head..^tail]);
            _setting = false;
        }

        if (fresh)
        {
            _editor.Document.UndoStack.ClearAll();
            _editor.CaretOffset = 0;
        }
    }

    /// <summary>This method types over part of the text, as the user would.</summary>
    /// <param name="find">The text to type over.</param>
    /// <param name="replacement">The text to put in its place.</param>
    public void Type(string find, string replacement)
    {
        var at = Text.IndexOf(find, StringComparison.Ordinal);
        _editor.Document.Replace(at, find.Length, replacement);
    }

    /// <summary>This method lights up a stretch of text and scrolls to it.</summary>
    /// <param name="start">Where the stretch starts.</param>
    /// <param name="end">Where the stretch ends.</param>
    /// <remarks>It does not scroll if the user is working in the editor.</remarks>
    public void Highlight(int start, int end)
    {
        var length = _editor.Document.TextLength;
        _lit = (Math.Clamp(start, 0, length), Math.Clamp(end, 0, length));
        _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        if (end > start && !_editor.TextArea.IsKeyboardFocusWithin)
        {
            var line = _editor.Document.GetLineByOffset(_lit.Start).LineNumber;
            Dispatcher.UIThread.Post(() => _editor.ScrollToLine(line), DispatcherPriority.Background);
        }
    }

    /// <summary>This method marks errors, replacing any marked before.</summary>
    /// <param name="errors">The errors to mark.</param>
    public void SetErrors(IReadOnlyList<EditorError> errors)
    {
        Errors = errors;
        _editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        _messages.InvalidateVisual();
    }

    void IBackgroundRenderer.Draw(TextView view, DrawingContext context)
    {
        if (!view.VisualLinesValid)
            return;
        var document = _editor.Document;
        if (_lit.End > _lit.Start && _lit.End <= document.TextLength)
        {
            var segment = new TextSegment { StartOffset = _lit.Start, EndOffset = _lit.End };
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(view, segment))
                context.FillRectangle(Lit, rect);
        }

        // The first message of each line; a second would be drawn over it.
        foreach (var error in Errors.DistinctBy(e => e.Line))
        {
            var number = Math.Clamp(error.Line, 1, document.LineCount);
            if (view.GetVisualLine(number) is not { } visual)
                continue;
            var line = document.GetLineByNumber(number);
            var top = visual.VisualTop - view.ScrollOffset.Y;
            context.FillRectangle(Wrong, new Rect(0, top, view.Bounds.Width, visual.Height));

            double X(int column) =>
                view.GetVisualPosition(new TextViewPosition(number, column), VisualYPosition.LineTop).X - view.ScrollOffset.X;

            var end = X(line.Length + 1);
            var from = X(Math.Clamp(error.Column, 1, line.Length + 1));
            var until = Math.Max(end, from + 8);
            var under = top + visual.Height - 2;
            for (var x = from; x < until; x += 4)
            {
                context.DrawLine(Squiggle, new Point(x, under), new Point(x + 2, under + 2));
                context.DrawLine(Squiggle, new Point(x + 2, under + 2), new Point(x + 4, under));
            }

        }
    }

    /// <summary>This method shows a marked line's messages in full while the pointer is over it.</summary>
    /// <param name="point">Where the pointer is.</param>
    private void ShowTip(Point point)
    {
        var view = _editor.TextArea.TextView;
        var line = view.GetPosition(point + view.ScrollOffset)?.Line
            ?? view.GetVisualLineFromVisualTop(point.Y + view.ScrollOffset.Y)?.FirstDocumentLine.LineNumber;
        var messages = string.Join("\n", Errors.Where(e => e.Line == line).Select(e => e.Message));
        ToolTip.SetTip(view, messages.Length == 0 ? null : messages);
    }

    /// <summary>This method writes each message beside its line, or under it when there is no room.</summary>
    /// <param name="context">What to draw with.</param>
    /// <param name="layer">The layer being drawn.</param>
    /// <remarks>The messages are drawn above the text, so that one under its line can be read.</remarks>
    private void DrawMessages(DrawingContext context, Visual layer)
    {
        var view = _editor.TextArea.TextView;
        if (!view.VisualLinesValid || view.TranslatePoint(default, layer) is not { } origin)
            return;
        using var clip = context.PushClip(new Rect(origin, view.Bounds.Size));
        foreach (var error in Errors.DistinctBy(e => e.Line))
        {
            var number = Math.Clamp(error.Line, 1, _editor.Document.LineCount);
            if (view.GetVisualLine(number) is not { } visual)
                continue;
            var top = visual.VisualTop - view.ScrollOffset.Y;
            var end = view.GetVisualPosition(
                new TextViewPosition(number, _editor.Document.GetLineByNumber(number).Length + 1),
                VisualYPosition.LineTop).X - view.ScrollOffset.X;

            var text = new FormattedText(error.Message.ReplaceLineEndings(" "), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface(_editor.FontFamily, FontStyle.Italic), 12, Message);
            var at = new Point(end + 24, top);
            if (at.X + text.Width > view.Bounds.Width)
            {
                // No room beside the line, so under it, cut short if even that is too narrow.
                text.MaxTextWidth = Math.Max(40, view.Bounds.Width - 16);
                text.MaxLineCount = 1;
                text.Trimming = TextTrimming.CharacterEllipsis;
                at = new Point(Math.Max(8, view.Bounds.Width - text.Width - 8), top + visual.Height);
                context.FillRectangle(Under, new Rect(origin.X + at.X - 4, origin.Y + at.Y, text.Width + 8, visual.Height));
            }

            context.DrawText(text, origin + at);
        }
    }

    private sealed class MessageLayer : Control
    {
        private readonly CodeEditor _owner;

        public MessageLayer(CodeEditor owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context) => _owner.DrawMessages(context, this);
    }
}
