namespace Styria.PropertyGrid;

/// <summary>What kind of editor suits a property.</summary>
public enum GridEditor
{
    /// <summary>Any text.</summary>
    Text,
    /// <summary>A choice of true or false.</summary>
    TrueFalse,
    /// <summary>A choice from a list.</summary>
    Choice,
    /// <summary>A color.</summary>
    Color,
    /// <summary>A comma-separated list of rows or columns, with buttons to add and remove.</summary>
    Definitions,
    /// <summary>A handler's name, with the existing ones to pick from. Double-click activates.</summary>
    Handler,
}

/// <summary>One line of a property grid. Values are text, as a file would have them.</summary>
/// <param name="Name">The property's name.</param>
/// <param name="Category">The heading it goes under.</param>
/// <param name="Editor">How to edit it.</param>
/// <param name="Choices">The values to pick from, for a choice.</param>
/// <param name="Written">The value that has been set, or null if it hasn't.</param>
/// <param name="Current">The value in effect, shown faintly when nothing is set.</param>
/// <param name="TypeName">The type's name, for the description.</param>
/// <param name="Description">What the property is for.</param>
public sealed record GridProperty(
    string Name,
    string Category,
    GridEditor Editor,
    IReadOnlyList<string> Choices,
    string? Written,
    string? Current,
    string? TypeName = null,
    string? Description = null);
