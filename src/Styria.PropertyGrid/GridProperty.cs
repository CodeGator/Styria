namespace Styria.PropertyGrid;

/// <summary>This enum is the kind of editor that suits a property.</summary>
public enum GridEditor
{
    /// <summary>This value is for any text.</summary>
    Text,
    /// <summary>This value is for a choice of true or false.</summary>
    TrueFalse,
    /// <summary>This value is for a choice from a list.</summary>
    Choice,
    /// <summary>This value is for a color.</summary>
    Color,
    /// <summary>This value is for a list of rows or columns, with buttons to add and remove.</summary>
    /// <remarks>The list is comma-separated.</remarks>
    Definitions,
    /// <summary>This value is for a handler's name, with the existing ones to pick from.</summary>
    /// <remarks>Double-click activates it.</remarks>
    Handler,
}

/// <summary>This record is one line of a property grid.</summary>
/// <param name="Name">The property's name.</param>
/// <param name="Category">The heading it goes under.</param>
/// <param name="Editor">How to edit it.</param>
/// <param name="Choices">The values to pick from, for a choice.</param>
/// <param name="Written">The value that has been set, or null if it hasn't.</param>
/// <param name="Current">The value in effect, shown faintly when nothing is set.</param>
/// <param name="TypeName">The type's name, for the description.</param>
/// <param name="Description">What the property is for.</param>
/// <remarks>Values are text, as a file would have them.</remarks>
public sealed record GridProperty(
    string Name,
    string Category,
    GridEditor Editor,
    IReadOnlyList<string> Choices,
    string? Written,
    string? Current,
    string? TypeName = null,
    string? Description = null);
