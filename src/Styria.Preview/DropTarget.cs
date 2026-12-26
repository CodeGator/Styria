using Styria.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Styria.Preview;

/// <summary>This record is where something dragged would go.</summary>
/// <param name="ParentId">The element it would go in.</param>
/// <param name="Index">Its place among that element's children, not counting the dragged one.</param>
/// <param name="Mark">What to light up, in the preview's coordinates: a line in a gap, or a box.</param>
public sealed record DropTarget(int ParentId, int Index, Rect Mark);

// Working out where a dragged control would be dropped on the design.
public sealed partial class XamlPreview
{
    /// <summary>This constant is how close to a panel's edge a drop goes beside it instead of in it.</summary>
    private const double Edge = 6;

    /// <summary>This method works out where a drop at a point would go.</summary>
    /// <param name="document">The document this preview was drawn from.</param>
    /// <param name="point">A point of <see cref="Root"/>.</param>
    /// <param name="dragged">The element being moved, if it is one of the document's.</param>
    /// <returns>Where it would go, or null if nowhere.</returns>
    /// <remarks>It gives null if the drop would go nowhere.</remarks>
    public DropTarget? DropAt(XamlDocument document, Point point, int? dragged = null)
    {
        if (HitTest(point) is not { } hit)
            return null;

        // Nothing can be dropped on itself or inside itself; look around it instead.
        var id = hit.ElementId;
        if (dragged is { } moving && IsWithin(document, id, moving))
            id = document.Elements[moving].ParentId ?? 0;

        int? below = null;
        for (int? current = id; current is { } candidate; current = document.Elements[candidate].ParentId)
        {
            var element = document.Elements[candidate];
            var control = ControlFor(candidate);
            if (control is not null && HasRoom(document, element, dragged)
                && !(below is null && IsAtEdge(document, element, control, point, dragged)))
                return Into(document, element, control, point, dragged);
            below = candidate;
        }

        return null;
    }

    private static bool IsWithin(XamlDocument document, int id, int ancestor)
    {
        for (int? current = id; current is { } step; current = document.Elements[step].ParentId)
        {
            if (step == ancestor)
                return true;
        }

        return false;
    }

    /// <summary>This method tells whether a point is on the rim of a panel.</summary>
    /// <param name="document">The document.</param>
    /// <param name="element">The panel.</param>
    /// <param name="control">The control drawn for the panel.</param>
    /// <param name="point">The point.</param>
    /// <param name="dragged">The id of the element being dragged, or null.</param>
    /// <returns>True if the point is on the rim; otherwise, false.</returns>
    /// <remarks>It applies to a panel that sits in another that would take the drop.</remarks>
    private bool IsAtEdge(XamlDocument document, XamlElement element, Control control, Point point, int? dragged)
    {
        if (element.ParentId is not { } parent || !HasRoom(document, document.Elements[parent], dragged)
            || Bounds(control) is not { } bounds)
            return false;
        var across = ControlFor(parent) is StackPanel { Orientation: Orientation.Horizontal };
        var (at, from, to) = across ? (point.X, bounds.Left, bounds.Right) : (point.Y, bounds.Top, bounds.Bottom);
        return at - from < Edge || to - at < Edge;
    }

    private DropTarget Into(XamlDocument document, XamlElement element, Control control, Point point, int? dragged)
    {
        var children = document.Elements.Where(e => e.ParentId == element.Id && e.Id != dragged).ToList();
        var box = Bounds(control) ?? default;
        var placed = children
            .Select((child, index) => (index, bounds: ControlFor(child.Id) is { IsVisible: true } c ? Bounds(c) : null))
            .Where(c => c.bounds is not null)
            .Select(c => (c.index, bounds: c.bounds!.Value))
            .ToList();
        if (placed.Count == 0)
            return new DropTarget(element.Id, children.Count, box);

        // In a row or column the gaps are places; elsewhere a new control just goes last.
        if (control is not StackPanel stack)
            return new DropTarget(element.Id, children.Count, box);
        var across = stack.Orientation == Orientation.Horizontal;

        var next = placed.FindIndex(c => across ? point.X < c.bounds.Center.X : point.Y < c.bounds.Center.Y);
        var index = next < 0 ? children.Count : placed[next].index;
        var half = stack.Spacing / 2;
        var gap = next < 0
            ? (across ? placed[^1].bounds.Right : placed[^1].bounds.Bottom) + half
            : (across ? placed[next].bounds.Left : placed[next].bounds.Top) - half;
        var mark = across
            ? new Rect(gap - 1.5, box.Top, 3, box.Height)
            : new Rect(box.Left, gap - 1.5, box.Width, 3);
        return new DropTarget(element.Id, index, mark);
    }

    private Rect? Bounds(Control control) =>
        control.TranslatePoint(default, Root) is { } corner ? new Rect(corner, control.Bounds.Size) : null;
}
