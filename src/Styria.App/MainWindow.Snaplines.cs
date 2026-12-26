using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class shows the guides while a control is moved or resized.</summary>
public sealed partial class MainWindow
{
    private readonly List<Border> _guides = [];

    /// <summary>This property lists the guides on screen.</summary>
    public IReadOnlyList<Guide> Guides { get; private set; } = [];

    /// <summary>This method works out how much further the selected control's box should go to line up.</summary>
    /// <param name="box">Where the control would be.</param>
    /// <param name="across">The id of the control that is moved across, or null.</param>
    /// <param name="down">The id of the control that is moved down, or null.</param>
    /// <returns>How much further to go.</returns>
    /// <remarks>It also shows the guides.</remarks>
    private Vector SnapBox(Rect box, int? across, int? down)
    {
        if (_preview is null || _document is null || _selected is not { } id
            || _document.Elements[id].ParentId is not { } parent || BoxOf(parent) is not { } holder)
        {
            ShowGuides([]);
            return default;
        }

        var neighbours = _document.Elements.Where(e => e.ParentId == parent && !IsSelected(e.Id))
            .Select(e => BoxOf(e.Id)).OfType<Rect>().Where(r => r.Width > 0 && r.Height > 0).ToList();
        var containers = new List<Rect> { holder };
        if (_preview.ControlFor(parent) is Grid grid)
            containers.AddRange(Cells(grid, holder));

        var (by, guides) = Snapping.Snap(box, across, down, neighbours, containers);
        ShowGuides(guides);
        return by;
    }

    private Rect? BoxOf(int id)
    {
        var control = _document!.Elements[id].ParentId is null ? _preview!.Surface : _preview!.ControlFor(id);
        return control is { IsVisible: true } && control.TranslatePoint(default, _overlay) is { } at
            ? new Rect(at, control.Bounds.Size)
            : null;
    }

    private static IEnumerable<Rect> Cells(Grid grid, Rect box)
    {
        var columns = grid.ColumnDefinitions.Count > 0 ? grid.ColumnDefinitions.Select(c => c.ActualWidth).ToList() : [box.Width];
        var rows = grid.RowDefinitions.Count > 0 ? grid.RowDefinitions.Select(r => r.ActualHeight).ToList() : [box.Height];
        var y = box.Y;
        foreach (var height in rows)
        {
            var x = box.X;
            foreach (var width in columns)
            {
                yield return new Rect(x, y, width, height);
                x += width;
            }

            y += height;
        }
    }

    private void ShowGuides(IReadOnlyList<Guide> guides)
    {
        Guides = guides;
        while (_guides.Count < guides.Count)
        {
            var line = new Border { Background = Brushes.DeepPink, IsHitTestVisible = false };
            _guides.Add(line);
            _overlay.Children.Add(line);
        }

        for (var i = 0; i < _guides.Count; i++)
        {
            _guides[i].IsVisible = i < guides.Count;
            if (i >= guides.Count)
                continue;
            var guide = guides[i];
            var length = Math.Max(1, guide.To - guide.From);
            Place(_guides[i], guide.Upright
                ? new Rect(guide.At - 0.5, guide.From, 1, length)
                : new Rect(guide.From, guide.At - 0.5, length, 1));
        }
    }
}
