using Styria.Model;
using Avalonia.Controls;

namespace Styria.Preview;

/// <summary>This record is a control that can be added, and the XAML written for it.</summary>
/// <param name="Space">The namespace of a project's own control; null for Avalonia's.</param>
/// <param name="Assembly">Its assembly, if that isn't the one of the project being edited.</param>
/// <param name="IsForm">Whether it is a user control, made as a form of its own.</param>
/// <param name="Library">The package it comes from; null for the project's own.</param>
/// <param name="Unprefixed">Whether its library puts it among Avalonia's, to be written without a prefix.</param>
/// <param name="Name">The control's name.</param>
/// <param name="Xaml">The XAML written for it.</param>
public sealed record PaletteItem(
    string Name, string Xaml, string? Space = null, string? Assembly = null, bool IsForm = false,
    string? Library = null, bool Unprefixed = false);

// The controls that can be added, and where a new one goes.
public sealed partial class XamlPreview
{
    /// <summary>This property lists the controls of Avalonia that can be added.</summary>
    public static IReadOnlyList<PaletteItem> Palette { get; } =
    [
        new("TextBlock", "<TextBlock Text=\"Text\" />"),
        new("Button", "<Button Content=\"Button\" />"),
        new("TextBox", "<TextBox PlaceholderText=\"Text\" />"),
        new("CheckBox", "<CheckBox Content=\"Check box\" />"),
        new("RadioButton", "<RadioButton Content=\"Option\" />"),
        new("ComboBox", "<ComboBox PlaceholderText=\"Choose\" />"),
        new("Slider", "<Slider Maximum=\"100\" />"),
        new("ProgressBar", "<ProgressBar Value=\"50\" />"),
        new("Separator", "<Separator />"),
        new("StackPanel", "<StackPanel Spacing=\"8\" />"),
        new("Grid", "<Grid />"),
        new("Border", "<Border BorderBrush=\"Gray\" BorderThickness=\"1\" Padding=\"8\" />"),
    ];

    /// <summary>This method works out where a new control goes for a selection.</summary>
    /// <param name="document">The document.</param>
    /// <param name="selected">The id of the selected element, or null.</param>
    /// <returns>The containing element and the element to go after, or null if there is nowhere.</returns>
    /// <remarks>
    /// It goes inside the selected element if it has room, otherwise after it in the nearest element
    /// around it that does.
    /// </remarks>
    public static (int ParentId, int? AfterId)? PlaceFor(XamlDocument document, int? selected)
    {
        int? child = null;
        for (int? id = selected ?? 0; id is { } current; id = document.Elements[current].ParentId)
        {
            if (HasRoom(document, document.Elements[current]))
                return (current, child);
            child = current;
        }

        // Nothing around the selection has room, so use the first panel that does.
        var panel = document.Elements.FirstOrDefault(e => HasRoom(document, e));
        return panel is null ? null : (panel.Id, null);
    }

    /// <summary>This method works out where a copy of an element goes, or something pasted on it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="id">The id of the element.</param>
    /// <returns>The containing element and the element to go after, or null if there is nowhere.</returns>
    /// <remarks>It goes next to the element.</remarks>
    public static (int ParentId, int? AfterId)? PlaceBeside(XamlDocument document, int id) =>
        document.Elements[id].ParentId is { } parent && HasRoom(document, document.Elements[parent])
            ? (parent, id)
            : PlaceFor(document, id);

    /// <summary>This method tells whether an element has room for another.</summary>
    /// <param name="document">The document.</param>
    /// <param name="element">The element.</param>
    /// <param name="leaving">The id of an element that is being moved out, or null.</param>
    /// <returns>True if there is room; otherwise, false.</returns>
    /// <remarks>A panel always has room. A box with one child has room only while it is empty.</remarks>
    private static bool HasRoom(XamlDocument document, XamlElement element, int? leaving = null)
    {
        if (element.NamespaceUri != AvaloniaNamespace || FindType(element.NamespaceUri, element.LocalName) is not { } type)
            return false;
        if (typeof(Panel).IsAssignableFrom(type))
            return true;

        // Of the content controls, only those meant for laying things out.
        var holdsOne = typeof(Decorator).IsAssignableFrom(type) || typeof(ScrollViewer).IsAssignableFrom(type)
            || typeof(UserControl).IsAssignableFrom(type) || typeof(Window).IsAssignableFrom(type);
        return holdsOne
            && !element.HasText
            && !element.Attributes.Any(a => a.Name is "Content" or "Child")
            && !document.Elements.Any(e => e.ParentId == element.Id && e.Id != leaving
                && (!e.LocalName.Contains('.') || e.LocalName.EndsWith(".Content", StringComparison.Ordinal)
                    || e.LocalName.EndsWith(".Child", StringComparison.Ordinal)));
    }
}
