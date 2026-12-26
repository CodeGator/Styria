using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class resizes the selected control by its handles, and moves it.</summary>
/// <remarks>It moves a control only where it is free to be moved.</remarks>
public sealed partial class MainWindow
{
    private const double HandleSize = 8;

    private readonly List<(Border Grip, int Across, int Down)> _handles = [];
    private (int Across, int Down, Point Start, Rect Box)? _sizing;
    private Thickness _edges;
    private Vector? _moveBy;

    /// <summary>This method resizes a control by how far each of its edges moves.</summary>
    /// <param name="id">The id of the control.</param>
    /// <param name="edges">How far each edge moves.</param>
    public void Resize(int id, Thickness edges)
    {
        if (_preview is not { } preview)
            return;
        Edit("Resized", copy =>
        {
            preview.Resize(copy, id, edges);
            return id;
        });
    }

    private void AddHandles()
    {
        foreach (var (across, down, cursor) in new[]
        {
            (-1, -1, StandardCursorType.TopLeftCorner), (0, -1, StandardCursorType.TopSide),
            (1, -1, StandardCursorType.TopRightCorner), (-1, 0, StandardCursorType.LeftSide),
            (1, 0, StandardCursorType.RightSide), (-1, 1, StandardCursorType.BottomLeftCorner),
            (0, 1, StandardCursorType.BottomSide), (1, 1, StandardCursorType.BottomRightCorner),
        })
        {
            var grip = new Border
            {
                Width = HandleSize,
                Height = HandleSize,
                Background = Brushes.White,
                BorderBrush = Brushes.DodgerBlue,
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(cursor),
                IsVisible = false,
            };
            grip.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed || OutlineBox() is not { } box)
                    return;
                e.Handled = true;
                _overlay.Focus();
                _sizing = (across, down, e.GetPosition(_overlay), box);
                _edges = default;
                e.Pointer.Capture(grip);
            };
            grip.PointerMoved += (_, e) => Size(e.GetPosition(_overlay), !e.KeyModifiers.HasFlag(KeyModifiers.Alt));
            grip.PointerReleased += (_, e) =>
            {
                e.Handled = true;
                EndSizing();
            };
            grip.PointerCaptureLost += (_, _) =>
            {
                _sizing = null;
                ShowGuides([]);
            };
            _handles.Add((grip, across, down));
            _overlay.Children.Add(grip);
        }
    }

    private Rect? OutlineBox()
    {
        var control = _selected is { } id
            ? _document?.Elements[id].ParentId is null ? _preview?.Surface : _preview?.ControlFor(id)
            : null;
        return control?.TranslatePoint(default, _overlay) is { } at ? new Rect(at, control.Bounds.Size) : null;
    }

    private void PlaceHandles(Rect? box)
    {
        var root = _selected is { } id && _document?.Elements[id].ParentId is null;
        foreach (var (grip, across, down) in _handles)
        {
            // The window itself grows only to the right and down.
            grip.IsVisible = box is not null && (!root || (across >= 0 && down >= 0));
            if (box is not { } r)
                continue;
            Canvas.SetLeft(grip, r.X + r.Width * (across + 1) / 2 - HandleSize / 2);
            Canvas.SetTop(grip, r.Y + r.Height * (down + 1) / 2 - HandleSize / 2);
        }
    }

    private void Size(Point pointer, bool snap)
    {
        if (_sizing is not { } sizing)
            return;
        var by = pointer - sizing.Start;
        _edges = new Thickness(sizing.Across < 0 ? by.X : 0, sizing.Down < 0 ? by.Y : 0,
            sizing.Across > 0 ? by.X : 0, sizing.Down > 0 ? by.Y : 0);
        var box = sizing.Box;
        if (snap)
        {
            var more = SnapBox(new Rect(box.X + _edges.Left, box.Y + _edges.Top,
                box.Width - _edges.Left + _edges.Right, box.Height - _edges.Top + _edges.Bottom),
                sizing.Across, sizing.Down);
            _edges = new Thickness(_edges.Left + (sizing.Across < 0 ? more.X : 0),
                _edges.Top + (sizing.Down < 0 ? more.Y : 0), _edges.Right + (sizing.Across > 0 ? more.X : 0),
                _edges.Bottom + (sizing.Down > 0 ? more.Y : 0));
        }
        else
        {
            ShowGuides([]);
        }

        var width = Math.Max(4, box.Width - _edges.Left + _edges.Right);
        var height = Math.Max(4, box.Height - _edges.Top + _edges.Bottom);
        Outline(new Rect(box.X + _edges.Left, box.Y + _edges.Top, width, height));
        _status.Text = $"{Math.Round(width)} × {Math.Round(height)}. Alt stops snapping, Esc cancels.";
    }

    private void EndSizing()
    {
        if (_sizing is null)
            return;
        _sizing = null;
        ShowGuides([]);
        if (_selected is { } id && _edges != default)
            Resize(id, _edges);
        PlaceOutline();
    }

    private void Outline(Rect box)
    {
        _outline.IsVisible = true;
        Place(_outline, box);
        PlaceHandles(box);
    }

    /// <summary>This method tells whether a drag moves an element about where it is.</summary>
    /// <param name="e">The pointer's event data.</param>
    /// <param name="element">The id of the element.</param>
    /// <param name="start">Where the drag started.</param>
    /// <returns>True if it moves about freely; otherwise, false.</returns>
    /// <remarks>The alternative is moving it to another place.</remarks>
    private bool MovesFreely(PointerEventArgs e, int element, Point start)
    {
        if (_preview is null || _document is null || !_designer.IsVisible
            || !_preview.IsFreelyPlaced(_document, element)
            || !new Rect(_designer.Bounds.Size).Contains(At(e, _designer))
            || (_tree.IsEffectivelyVisible && new Rect(_tree.Bounds.Size).Contains(At(e, _tree))))
            return false;
        var over = _preview.DropAt(_document, At(e, _preview.Root), element);
        if (_others.Count == 0 && over is not null && over.ParentId != _document.Elements[element].ParentId)
            return false;

        _moveBy = At(e, this) - start;
        if (OutlineBox() is { } box)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
                ShowGuides([]);
            else
                _moveBy += SnapBox(box.Translate(_moveBy.Value), null, null);
            Outline(box.Translate(_moveBy.Value));
            PlaceOthers(_moveBy.Value);
        }
        _status.Text = $"Move by {Math.Round(_moveBy.Value.X)}, {Math.Round(_moveBy.Value.Y)}. Alt stops snapping, Esc cancels.";
        return true;
    }
}
