using System.Globalization;
using System.Reflection;
using Styria.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Styria.Preview;

/// <summary>This enum is the kind of editor that suits a property.</summary>
public enum PropertyEditor
{
    /// <summary>This value is for any text.</summary>
    Text,
    /// <summary>This value is for a choice of true or false.</summary>
    TrueFalse,
    /// <summary>This value is for a choice from a list.</summary>
    Choice,
    /// <summary>This value is for a color.</summary>
    Color,
    /// <summary>This value is for a list of row or column definitions.</summary>
    Definitions,
}

/// <summary>This record is a property that can be written on an element.</summary>
/// <param name="Name">The attribute's name, such as Width or Grid.Row.</param>
/// <param name="Group">The heading it is listed under.</param>
/// <param name="Editor">How to edit it.</param>
/// <param name="Choices">The values to pick from, for a choice.</param>
/// <param name="Current">What it is now in the preview, if that can be told.</param>
/// <param name="TypeName">The name of its type.</param>
/// <param name="Description">What it is for, where its library says.</param>
public sealed record PropertyInfoItem(
    string Name, string Group, PropertyEditor Editor, IReadOnlyList<string> Choices, string? Current,
    string TypeName, string? Description);

// The properties that can be set on an element, and the editors that suit them.
public sealed partial class XamlPreview
{
    private static readonly string[] Common =
    [
        "Name", "Classes", "Content", "Text", "Header", "PlaceholderText", "IsChecked", "Value", "Minimum",
        "Maximum", "Orientation", "Spacing", "RowDefinitions", "ColumnDefinitions", "IsEnabled", "IsVisible",
    ];

    private static readonly string[] Layout =
    [
        "Width", "Height", "MinWidth", "MinHeight", "MaxWidth", "MaxHeight", "Margin", "Padding",
        "HorizontalAlignment", "VerticalAlignment", "HorizontalContentAlignment", "VerticalContentAlignment",
        "ZIndex", "ClipToBounds",
    ];

    private static readonly string[] Appearance =
    [
        "Background", "Foreground", "BorderBrush", "BorderThickness", "CornerRadius", "FontFamily", "FontSize",
        "FontStyle", "FontWeight", "Opacity", "TextAlignment", "TextWrapping", "ToolTip.Tip",
    ];

    /// <summary>This method lists every property that can be set on an element.</summary>
    /// <param name="document">The document.</param>
    /// <param name="elementId">The id of the element.</param>
    /// <returns>The properties.</returns>
    /// <remarks>They are in the order to show them.</remarks>
    public IReadOnlyList<PropertyInfoItem> PropertiesOf(XamlDocument document, int elementId)
    {
        var element = document.Elements[elementId];
        if (FindType(element.NamespaceUri, element.LocalName) is not { } type || !typeof(Control).IsAssignableFrom(type))
            return [];
        var control = ControlFor(elementId);
        if (control is not null && !type.IsInstanceOfType(control))
            control = null;

        var parent = element.ParentId is { } parentId ? document.Elements[parentId] : null;
        var found = Settable(type, parent is null ? null : FindType(parent.NamespaceUri, parent.LocalName),
            parent?.LocalName, control);

        // A property written as an element can't also be written as an attribute.
        foreach (var child in document.Elements.Where(e => e.ParentId == elementId && e.LocalName.Contains('.')))
            found.Remove(child.LocalName[(child.LocalName.IndexOf('.') + 1)..]);

        string[] groups = ["Common", "Layout", "Appearance", "Other"];
        return found.Values
            .OrderBy(p => p.Group.StartsWith("In the", StringComparison.Ordinal) ? -1 : Array.IndexOf(groups, p.Group))
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>This method lists what a type has to set, with what a panel around it adds.</summary>
    /// <param name="type">The type.</param>
    /// <param name="parentType">The type of the panel around it, or null.</param>
    /// <param name="parentName">The name of the panel around it, or null.</param>
    /// <param name="control">The control drawn for it, or null.</param>
    /// <returns>The properties, by name.</returns>
    private static Dictionary<string, PropertyInfoItem> Settable(
        Type type, Type? parentType, string? parentName, Control? control)
    {
        var found = new Dictionary<string, PropertyInfoItem>();
        // The most derived of properties that share a name comes first.
        for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var property in declaring.GetProperties(flags))
            {
                if (property.GetIndexParameters().Length > 0 || found.ContainsKey(property.Name))
                    continue;
                // Classes can only be added to, but XAML writes them like any other.
                var settable = property.SetMethod?.IsPublic == true || property.Name == "Classes";
                if (settable && EditorFor(property.PropertyType, property.Name) is { } editor)
                {
                    found[property.Name] = Item(property.Name, GroupOf(property.Name), editor,
                        property.PropertyType, control is null ? null : () => property.GetValue(control),
                        Documentation.Property(declaring, property.Name));
                }
            }
        }

        if (parentType is not null && typeof(Panel).IsAssignableFrom(parentType))
            AddAttached(found, parentType, $"In the {parentName}", control, null);
        AddAttached(found, typeof(ToolTip), "Appearance", control, "Tip");
        return found;
    }

    private static void AddAttached(
        Dictionary<string, PropertyInfoItem> found, Type owner, string group, Control? control, string? only)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        foreach (var field in owner.GetFields(flags))
        {
            if (field.GetValue(null) is not AvaloniaProperty { IsAttached: true, IsReadOnly: false } property
                || (only is not null && property.Name != only)
                // Not what every control has, such as Visual.FlowDirection, only what panels add.
                || (only is null && !typeof(Panel).IsAssignableFrom(field.DeclaringType))
                || EditorFor(property.PropertyType, property.Name) is not { } editor)
                continue;
            var name = $"{field.DeclaringType!.Name}.{property.Name}";
            found[name] = Item(name, group, editor, property.PropertyType,
                control is null ? null : () => control.GetValue(property),
                Documentation.Property(field.DeclaringType, property.Name));
        }
    }

    private static PropertyInfoItem Item(
        string name, string group, PropertyEditor editor, Type type, Func<object?>? read, string? description)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        string? current = null;
        try
        {
            current = read?.Invoke() switch
            {
                null => null,
                ISolidColorBrush brush => brush.Color.ToString(),
                double number when double.IsNaN(number) => "Auto",
                IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
                string text => text,
                bool flag => flag ? "True" : "False",
                Thickness or CornerRadius => read.Invoke()!.ToString(),
                var other when editor == PropertyEditor.Choice => other.ToString(),
                _ => null,
            };
        }
        catch (Exception)
        {
            // A property of the project's own may throw; it just shows no current value.
        }

        var typeName = bare == type ? bare.Name : bare.Name + "?";
        return new PropertyInfoItem(
            name, group, editor, bare.IsEnum ? Enum.GetNames(bare) : [], current, typeName, description);
    }

    private static string GroupOf(string name) =>
        Common.Contains(name) ? "Common"
        : Layout.Contains(name) ? "Layout"
        : Appearance.Contains(name) ? "Appearance"
        : "Other";

    /// <summary>This method finds the editor for a type.</summary>
    /// <param name="type">The type of the property.</param>
    /// <param name="name">The name of the property.</param>
    /// <returns>The editor, or null.</returns>
    /// <remarks>It gives null if the type can't be written as one attribute.</remarks>
    private static PropertyEditor? EditorFor(Type type, string name)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;
        if (name is "RowDefinitions" or "ColumnDefinitions")
            return PropertyEditor.Definitions;
        if (bare == typeof(bool))
            return PropertyEditor.TrueFalse;
        if (bare.IsEnum)
            return PropertyEditor.Choice;
        if (bare == typeof(IBrush) || bare == typeof(Color))
            return PropertyEditor.Color;
        if (bare == typeof(string) || bare == typeof(object) || bare.IsPrimitive || bare == typeof(decimal)
            || bare == typeof(FontFamily) || name == "Classes"
            || bare.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, [typeof(string)]) is not null)
            return PropertyEditor.Text;
        return null;
    }
}
