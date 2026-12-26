namespace Styria.Model;

/// <summary>This record is an attribute, with where it sits in the text.</summary>
/// <param name="Name">The name as written, prefix included.</param>
/// <param name="NamespaceUri">The namespace of its prefix, or empty.</param>
/// <param name="Value">The value with entities decoded.</param>
/// <param name="Start">Where the name starts.</param>
/// <param name="ValueStart">Where the value starts, after the opening quote.</param>
/// <param name="ValueLength">The length of the value as written.</param>
/// <remarks>That lets it be changed in place.</remarks>
public sealed record XamlAttribute(
    string Name, string NamespaceUri, string Value, int Start, int ValueStart, int ValueLength)
{
    /// <summary>This property gets the position just after the closing quote.</summary>
    public int End => ValueStart + ValueLength + 1;

    /// <summary>This property tells whether the attribute declares a namespace.</summary>
    /// <remarks>Otherwise it sets a value.</remarks>
    public bool IsNamespaceDeclaration => Name == "xmlns" || Name.StartsWith("xmlns:", StringComparison.Ordinal);
}

/// <summary>This record is an element of the document.</summary>
/// <param name="Id">Its place in document order, which an attribute edit doesn't change.</param>
/// <param name="ParentId">The containing element, or null for the root.</param>
/// <param name="Name">The name as written.</param>
/// <param name="LocalName">The name without its prefix.</param>
/// <param name="NamespaceUri">The element's namespace.</param>
/// <param name="Line">The line of the name, from 1.</param>
/// <param name="Column">The column of the name, from 1.</param>
/// <param name="NameEnd">The position just after the name in the start tag.</param>
/// <param name="Attributes">The attributes in the order written.</param>
/// <param name="Start">Where the element's opening angle bracket is.</param>
/// <param name="End">The position just after the element.</param>
/// <param name="EndTagStart">Where the end tag starts, or null for a self-closing element.</param>
/// <param name="HasText">Whether there is text directly inside it.</param>
public sealed record XamlElement(
    int Id,
    int? ParentId,
    string Name,
    string LocalName,
    string NamespaceUri,
    int Line,
    int Column,
    int NameEnd,
    IReadOnlyList<XamlAttribute> Attributes,
    int Start,
    int End,
    int? EndTagStart,
    bool HasText);
