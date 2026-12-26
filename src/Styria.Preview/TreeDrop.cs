using Styria.Model;

namespace Styria.Preview;

/// <summary>This enum is where on a row of the tree a drop goes.</summary>
public enum TreeZone
{
    /// <summary>This value drops before the row, as its sibling.</summary>
    Before,
    /// <summary>This value drops inside the row's element.</summary>
    Into,
    /// <summary>This value drops after the row, as its sibling.</summary>
    After,
}

// Working out where a control dropped on a row of the tree would go.
public sealed partial class XamlPreview
{
    /// <summary>This method works out where something dropped on a row of the tree would go.</summary>
    /// <param name="document">The document the tree shows.</param>
    /// <param name="over">The element of the row.</param>
    /// <param name="down">How far down the row the pointer is, from 0 to 1.</param>
    /// <param name="dragged">The element being moved, if it is one of the document's.</param>
    /// <returns>The containing element, the place among its children and the part of the row, or null if nowhere.</returns>
    /// <remarks>
    /// It gives null if nowhere. The top of a row means before it, the bottom after it, and the middle
    /// inside it, as far as each is possible.
    /// </remarks>
    public static (int ParentId, int Index, TreeZone Zone)? TreeDrop(
        XamlDocument document, int over, double down, int? dragged = null)
    {
        if (dragged is { } moving && IsWithin(document, over, moving))
            return null;

        var element = document.Elements[over];
        var inside = HasRoom(document, element, dragged);
        var siblings = element.ParentId is { } p
            ? document.Elements.Where(e => e.ParentId == p && e.Id != dragged).ToList()
            : [];
        var place = siblings.FindIndex(e => e.Id == over);
        var beside = element.ParentId is { } q && HasRoom(document, document.Elements[q], dragged);
        // Nothing goes above a property such as Window.Styles, nor between two of them.
        var before = beside && !IsProperty(element);
        var after = beside && !(place + 1 < siblings.Count && IsProperty(siblings[place + 1]));

        TreeZone zone;
        if (inside && !(before && down < 0.25) && !(after && down > 0.75))
            zone = TreeZone.Into;
        else if (before && (down < 0.5 || !after))
            zone = TreeZone.Before;
        else if (after)
            zone = TreeZone.After;
        else
            return null;

        var children = document.Elements.Where(e => e.ParentId == over && e.Id != dragged).ToList();
        if (zone == TreeZone.Into)
            return (over, children.Count, zone);
        // Just under an open panel's row is where its first child shows.
        if (zone == TreeZone.After && inside && children.Count > 0)
            return (over, children.TakeWhile(IsProperty).Count(), zone);
        return (element.ParentId!.Value, zone == TreeZone.Before ? place : place + 1, zone);
    }

    private static bool IsProperty(XamlElement element) => element.LocalName.Contains('.');
}
