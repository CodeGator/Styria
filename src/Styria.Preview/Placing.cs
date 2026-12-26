using System.Globalization;
using Styria.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Styria.Preview;

/// <summary>This class holds the XAML for moving and resizing a control.</summary>
/// <remarks>
/// XAML arranges controls in panels, so where one is comes from its alignment and margin, or in a
/// Canvas from its place there.
/// </remarks>
public sealed partial class XamlPreview
{
    private const double Smallest = 4;

    /// <summary>This method tells whether an element can be put anywhere in what holds it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the element.</param>
    /// <returns>True if it can be put anywhere; otherwise, false.</returns>
    /// <remarks>
    /// A panel that lines its children up decides that itself, and there a drag changes the order.
    /// </remarks>
    public bool IsFreelyPlaced(XamlDocument document, int id) =>
        ControlFor(id) is { } control && document.Elements[id].ParentId is not null
        && (control.Parent is Canvas or Grid or Decorator or ContentControl
            or Avalonia.Controls.Presenters.ContentPresenter
            || control.Parent?.GetType() == typeof(Panel));

    /// <summary>This method writes a move of a control into a copy of the document.</summary>
    /// <param name="by">How far, in the preview.</param>
    /// <param name="from">
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the element.</param>
    /// Where the drag began, in the preview's coordinates; with it, a drag to another cell of a
    /// Grid moves the control to that cell.
    /// </param>
    /// <remarks>The copy is of the document this preview was drawn from.</remarks>
    public void Move(XamlDocument document, int id, Vector by, Point? from = null)
    {
        if (ControlFor(id) is not { } control)
            return;
        var (dx, dy) = (Math.Round(by.X), Math.Round(by.Y));

        if (from is { } start && control.Parent is Grid grid && Root.TranslatePoint(start, grid) is { } was
            && Root.TranslatePoint(start + by, grid) is { } now)
        {
            var (column, across) = Cell(grid.ColumnDefinitions.Select(c => c.ActualWidth), was.X, now.X);
            var (row, down) = Cell(grid.RowDefinitions.Select(r => r.ActualHeight), was.Y, now.Y);
            if (column != 0)
                Set(document, id, "Grid.Column", Number(Math.Max(0, Grid.GetColumn(control) + column)));
            if (row != 0)
                Set(document, id, "Grid.Row", Number(Math.Max(0, Grid.GetRow(control) + row)));
            // What is left is the move within the cell.
            (dx, dy) = (dx - Math.Round(across), dy - Math.Round(down));
        }

        if (control.Parent is Canvas)
        {
            MoveInCanvas(document, id, control, dx, dy);
            return;
        }

        var margin = control.Margin;
        var (left, right, top, bottom) = (margin.Left, margin.Right, margin.Top, margin.Bottom);
        if (dx != 0)
        {
            switch (control.HorizontalAlignment)
            {
                case HorizontalAlignment.Stretch when double.IsNaN(control.Width):
                    // Held where it is put rather than stretched, at the size it had.
                    Set(document, id, "Width", Number(control.Bounds.Width));
                    Set(document, id, "HorizontalAlignment", "Left");
                    (left, right) = (left + dx, 0);
                    break;
                case HorizontalAlignment.Left:
                    left += dx;
                    break;
                case HorizontalAlignment.Right:
                    right -= dx;
                    break;
                default:
                    (left, right) = (left + dx, right - dx);
                    break;
            }
        }

        if (dy != 0)
        {
            switch (control.VerticalAlignment)
            {
                case VerticalAlignment.Stretch when double.IsNaN(control.Height):
                    Set(document, id, "Height", Number(control.Bounds.Height));
                    Set(document, id, "VerticalAlignment", "Top");
                    (top, bottom) = (top + dy, 0);
                    break;
                case VerticalAlignment.Top:
                    top += dy;
                    break;
                case VerticalAlignment.Bottom:
                    bottom -= dy;
                    break;
                default:
                    (top, bottom) = (top + dy, bottom - dy);
                    break;
            }
        }

        SetMargin(document, id, margin, new Thickness(left, top, right, bottom));
    }

    /// <summary>This method writes a resize, given how far each edge is moved.</summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the element.</param>
    /// <param name="edges">How far each edge moves.</param>
    public void Resize(XamlDocument document, int id, Thickness edges)
    {
        var root = document.Elements[id].ParentId is null;
        var control = root ? Surface : ControlFor(id);
        if (control is null)
            return;
        var (dl, dt, dr, db) = (Math.Round(edges.Left), Math.Round(edges.Top), Math.Round(edges.Right),
            Math.Round(edges.Bottom));
        var width = Math.Max(Smallest, Math.Round(control.Bounds.Width) - dl + dr);
        var height = Math.Max(Smallest, Math.Round(control.Bounds.Height) - dt + db);
        var across = dl != 0 || dr != 0;
        var down = dt != 0 || db != 0;
        if (across)
            Set(document, id, "Width", Number(width));
        if (down)
            Set(document, id, "Height", Number(height));
        if (root)
            return;

        if (control.Parent is Canvas)
        {
            // Only the edge it is placed from moves it.
            MoveInCanvas(document, id, control,
                double.IsNaN(Canvas.GetLeft(control)) && !double.IsNaN(Canvas.GetRight(control)) ? dr : dl,
                double.IsNaN(Canvas.GetTop(control)) && !double.IsNaN(Canvas.GetBottom(control)) ? db : dt);
            return;
        }

        var margin = control.Margin;
        var (left, right, top, bottom) = (margin.Left, margin.Right, margin.Top, margin.Bottom);
        var stack = control.Parent as StackPanel;
        // Along the way a panel lines things up, the panel says where each starts.
        var lined = control.Parent is WrapPanel or DockPanel;
        if (across && !lined && stack?.Orientation != Orientation.Horizontal)
        {
            switch (control.HorizontalAlignment)
            {
                case HorizontalAlignment.Stretch when double.IsNaN(control.Width):
                    Set(document, id, "HorizontalAlignment", "Left");
                    (left, right) = (left + dl, 0);
                    break;
                case HorizontalAlignment.Left:
                    left += dl;
                    break;
                case HorizontalAlignment.Right:
                    right -= dr;
                    break;
                default:
                    var shift = Math.Round((dl + dr) / 2);
                    (left, right) = (left + shift, right - shift);
                    break;
            }
        }

        if (down && !lined && stack is not { Orientation: Orientation.Vertical })
        {
            switch (control.VerticalAlignment)
            {
                case VerticalAlignment.Stretch when double.IsNaN(control.Height):
                    Set(document, id, "VerticalAlignment", "Top");
                    (top, bottom) = (top + dt, 0);
                    break;
                case VerticalAlignment.Top:
                    top += dt;
                    break;
                case VerticalAlignment.Bottom:
                    bottom -= db;
                    break;
                default:
                    var shift = Math.Round((dt + db) / 2);
                    (top, bottom) = (top + shift, bottom - shift);
                    break;
            }
        }

        SetMargin(document, id, margin, new Thickness(left, top, right, bottom));
    }

    private static void MoveInCanvas(XamlDocument document, int id, Control control, double dx, double dy)
    {
        var (left, right) = (Canvas.GetLeft(control), Canvas.GetRight(control));
        var (top, bottom) = (Canvas.GetTop(control), Canvas.GetBottom(control));
        if (dx != 0)
        {
            if (double.IsNaN(left) && !double.IsNaN(right))
                Set(document, id, "Canvas.Right", Number(right - dx));
            else
                Set(document, id, "Canvas.Left", Number((double.IsNaN(left) ? 0 : left) + dx));
        }

        if (dy != 0)
        {
            if (double.IsNaN(top) && !double.IsNaN(bottom))
                Set(document, id, "Canvas.Bottom", Number(bottom - dy));
            else
                Set(document, id, "Canvas.Top", Number((double.IsNaN(top) ? 0 : top) + dy));
        }
    }

    /// <summary>This method works out how many cells a drag has gone, and how far apart they start.</summary>
    /// <param name="sizes">The sizes of the cells.</param>
    /// <param name="from">Where the drag started.</param>
    /// <param name="to">Where the drag is now.</param>
    /// <returns>How many cells, and how far apart they start.</returns>
    private static (int Cells, double Distance) Cell(IEnumerable<double> sizes, double from, double to)
    {
        var starts = new List<double> { 0 };
        foreach (var size in sizes)
            starts.Add(starts[^1] + size);
        int Index(double at) => Math.Max(0, starts.Take(Math.Max(1, starts.Count - 1)).Count(s => s <= at) - 1);
        var (a, b) = (Index(from), Index(to));
        return (b - a, starts[b] - starts[a]);
    }

    private static string Number(double value) => Math.Round(value).ToString(CultureInfo.InvariantCulture);

    private static void Set(XamlDocument document, int id, string name, string value)
    {
        Refuse(document, id, name);
        document.SetAttribute(id, name, value);
    }

    /// <summary>This method refuses to write over a binding or resource.</summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the element.</param>
    /// <param name="name">The name of the property.</param>
    /// <remarks>It says more than a number could.</remarks>
    private static void Refuse(XamlDocument document, int id, string name)
    {
        if (document.Elements[id].Attributes.Any(a => a.Name == name && a.Value.StartsWith('{')))
            throw new InvalidDataException($"{name} comes from a binding or resource. Change it in Properties.");
    }

    private static void SetMargin(XamlDocument document, int id, Thickness was, Thickness now)
    {
        if (was == now)
            return;
        Refuse(document, id, "Margin");
        var written = document.Elements[id].Attributes.Any(a => a.Name == "Margin");
        if (now == default)
        {
            if (written)
                document.RemoveAttribute(id, "Margin");
            return;
        }

        var (l, t, r, b) = (Number(now.Left), Number(now.Top), Number(now.Right), Number(now.Bottom));
        document.SetAttribute(id, "Margin",
            l == r && t == b ? l == t ? l : $"{l},{t}" : $"{l},{t},{r},{b}");
    }
}
