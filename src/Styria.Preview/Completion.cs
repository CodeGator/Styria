using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Styria.Preview;

/// <summary>This record is something that could be typed.</summary>
/// <param name="Text">What it is listed and matched as.</param>
/// <param name="Insert">What is written.</param>
/// <param name="CaretBack">How far before the end of that the caret is left.</param>
/// <param name="Description">A note on what it is, or null.</param>
public sealed record Suggestion(string Text, string Insert, int CaretBack = 0, string? Description = null);

/// <summary>This record holds the suggestions offered at one place in the text.</summary>
/// <param name="Items">The suggestions.</param>
/// <param name="Start">Where the replaced text starts.</param>
/// <remarks>It replaces the text from the start up to the caret.</remarks>
public sealed record Suggestions(int Start, IReadOnlyList<Suggestion> Items);

// Suggestions for what could be typed in XAML.
public sealed partial class XamlPreview
{
    private static readonly string[] MarkupExtensions = ["Binding", "StaticResource", "DynamicResource"];

    /// <summary>This method works out what could be typed at a position.</summary>
    /// <param name="handlers">The methods that could handle an event with these argument types.</param>
    /// <param name="text">The text.</param>
    /// <param name="offset">The caret's position in the text.</param>
    /// <returns>What could be typed, or null if there is nothing.</returns>
    /// <remarks>
    /// The text is read as it stands, since it is seldom sound XML while it is being typed.
    /// </remarks>
    public static Suggestions? Suggest(
        string text, int offset, Func<IReadOnlyCollection<string>, IReadOnlyList<string>>? handlers = null)
    {
        var caret = Read(text, offset);
        var spaces = Namespaces().Matches(text)
            .DistinctBy(m => m.Groups[1].Value)
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var (start, items) = caret.Place switch
        {
            Place.Element => (caret.Start, Elements(caret, spaces)),
            Place.EndTag when caret.Open.Count > 0 => (caret.Start, [new Suggestion(caret.Open[^1], caret.Open[^1] + ">")]),
            Place.Attribute => (caret.Start, Attributes(caret, spaces, text.AsSpan(offset))),
            Place.Value => Values(text, offset, caret, spaces, handlers),
            _ => (offset, []),
        };
        return items.Count == 0 ? null : new Suggestions(start, items);
    }

    private static Type? TypeNamed(string name, Dictionary<string, string> spaces)
    {
        var colon = name.IndexOf(':');
        var prefix = colon < 0 ? "" : name[..colon];
        return spaces.TryGetValue(prefix, out var space) ? FindType(space, name[(colon + 1)..]) : null;
    }

    private static List<Suggestion> Elements(Caret caret, Dictionary<string, string> spaces)
    {
        var found = new List<Suggestion>();
        var assemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).ToList();
        foreach (var (prefix, space) in spaces)
        {
            var colon = space.IndexOf(':');
            var own = colon > 0 && space[..colon] is "using" or "clr-namespace";
            if (!own && space != AvaloniaNamespace)
                continue;
            var within = own ? space[(colon + 1)..].Split(';')[0] : null;
            var types = assemblies
                .Where(a => own || a.GetName().Name?.StartsWith("Avalonia", StringComparison.Ordinal) == true)
                .SelectMany(a => a.GetExportedTypes())
                .Where(t => (within is null || t.Namespace == within) && CanBeWritten(t));
            found.AddRange(types.Select(t => prefix.Length == 0 ? t.Name : $"{prefix}:{t.Name}")
                .Select(name => new Suggestion(name, name)));
        }

        // Inside an element, its properties can be written as elements too.
        if (caret.Open.Count > 0 && TypeNamed(caret.Open[^1], spaces) is { } parent)
        {
            var names = Settable(parent, null, null, null).Keys.Where(n => !n.Contains('.')).Append("Styles").Append("Resources");
            found.AddRange(names.Select(n => $"{caret.Open[^1]}.{n}").Select(n => new Suggestion(n, n)));
        }

        return found.DistinctBy(s => s.Text).OrderBy(s => s.Text.Contains('.')).ThenBy(s => s.Text, StringComparer.Ordinal).ToList();
    }

    private static bool CanBeWritten(Type type) =>
        !type.IsAbstract && !type.IsGenericTypeDefinition && !type.IsNested
        && type.GetConstructor(Type.EmptyTypes) is not null
        && (typeof(Control).IsAssignableFrom(type)
            || type.Name is "Style" or "Setter" or "RowDefinition" or "ColumnDefinition" or "SolidColorBrush"
                or "LinearGradientBrush" or "GradientStop" or "ResourceDictionary");

    private static List<Suggestion> Attributes(Caret caret, Dictionary<string, string> spaces, ReadOnlySpan<char> after)
    {
        if (TypeNamed(caret.Element, spaces) is not { } type)
            return [];
        // Renaming an attribute that already has a value.
        var named = after.TrimStart().StartsWith("=");
        Suggestion Attribute(string name, string? description) =>
            named ? new Suggestion(name, name, 0, description) : new Suggestion(name, name + "=\"\"", 1, description);

        var parent = caret.Open.Count > 0 ? TypeNamed(caret.Open[^1], spaces) : null;
        var found = Settable(type, parent, caret.Open.Count > 0 ? caret.Open[^1] : null, null).Values
            // What the panel around it adds is the likeliest to be wanted.
            .OrderBy(p => p.Group.StartsWith("In the", StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => Attribute(p.Name, p.Description))
            .Concat(EventsOf(type).Select(e => Attribute(e.Name, e.Description)));
        if (spaces.ContainsKey("x"))
            found = found.Append(Attribute("x:Name", "The name code refers to it by."));
        return found.Where(s => !caret.Written.Contains(s.Text)).ToList();
    }

    private static (int Start, List<Suggestion> Items) Values(
        string text, int offset, Caret caret, Dictionary<string, string> spaces,
        Func<IReadOnlyCollection<string>, IReadOnlyList<string>>? handlers)
    {
        var typed = text[caret.Start..offset];
        static List<Suggestion> Plain(IEnumerable<string> values) => values.Select(v => new Suggestion(v, v)).ToList();

        if (typed.StartsWith('{'))
        {
            var space = typed.LastIndexOf(' ');
            if (space < 0)
                return (caret.Start, [.. MarkupExtensions
                    .Select(n => new Suggestion("{" + n, "{" + n + " }", 1))]);
            // The keys this file declares.
            return typed.Contains("Resource ", StringComparison.Ordinal)
                ? (caret.Start + space + 1, Plain(Keys().Matches(text).Select(m => m.Groups[1].Value).Distinct()))
                : (offset, []);
        }

        if (TypeNamed(caret.Element, spaces) is not { } type)
            return (offset, []);
        if (EventsOf(type).FirstOrDefault(e => e.Name == caret.Attribute) is { } raised)
            return (caret.Start, Plain(handlers?.Invoke(raised.ArgsTypes) ?? []));

        var parent = caret.Open.Count > 0 ? TypeNamed(caret.Open[^1], spaces) : null;
        if (!Settable(type, parent, "", null).TryGetValue(caret.Attribute, out var property))
            return (offset, []);
        var values = property.Editor switch
        {
            PropertyEditor.TrueFalse => ["True", "False"],
            PropertyEditor.Choice => property.Choices,
            PropertyEditor.Color => typeof(Colors).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToList(),
            _ => (IReadOnlyList<string>)[],
        };
        return (caret.Start, Plain(values));
    }

    /// <summary>This method reads up to the caret to see what it is in.</summary>
    /// <param name="text">The text.</param>
    /// <param name="offset">The caret's position in the text.</param>
    /// <returns>What the caret is in.</returns>
    private static Caret Read(string text, int offset)
    {
        var open = new List<string>();
        var nowhere = new Caret(Place.Nowhere, offset, "", "", open, []);
        var at = 0;
        while (true)
        {
            var tag = text.IndexOf('<', at);
            if (tag < 0 || tag >= offset)
                return nowhere;
            var rest = text.AsSpan(tag);
            var closer = rest.StartsWith("<!--") ? "-->" : rest.StartsWith("<![CDATA[") ? "]]>" : rest.StartsWith("<?") ? "?>" : null;
            if (closer is not null)
            {
                var end = text.IndexOf(closer, tag + 2, StringComparison.Ordinal);
                if (end < 0 || end + closer.Length > offset)
                    return nowhere;
                at = end + closer.Length;
                continue;
            }

            var i = tag + 1;
            var closing = i < text.Length && text[i] == '/';
            if (closing)
                i++;
            var nameStart = i;
            while (i < text.Length && IsNamePart(text[i]))
                i++;
            var name = text[nameStart..i];
            if (offset >= nameStart && offset <= i)
                return new Caret(closing ? Place.EndTag : Place.Element, nameStart, "", "", open, []);

            var written = new HashSet<string>();
            Caret? found = null;
            var attribute = "";
            var selfClosing = false;
            while (i < text.Length && text[i] is not ('>' or '<'))
            {
                if (IsNamePart(text[i]))
                {
                    var from = i;
                    while (i < text.Length && IsNamePart(text[i]))
                        i++;
                    attribute = text[from..i];
                    if (offset > from && offset <= i)
                        found = new Caret(Place.Attribute, from, name, "", open, written);
                    else
                        written.Add(attribute);
                }
                else if (text[i] is '"' or '\'')
                {
                    var end = text.IndexOf(text[i], i + 1);
                    // A value still open ends where the next tag starts.
                    var next = text.IndexOf('<', i + 1);
                    var unclosed = end < 0 || (next >= 0 && next < end);
                    var stop = unclosed ? (next < 0 ? text.Length : next) : end;
                    if (offset > i && offset <= stop)
                        found = new Caret(Place.Value, i + 1, name, attribute, [.. open], written);
                    i = unclosed ? stop : end + 1;
                }
                else
                {
                    if (i == offset && char.IsWhiteSpace(text[i - 1]))
                        found ??= new Caret(Place.Attribute, offset, name, "", open, written);
                    selfClosing = text[i] == '/';
                    i++;
                }
            }

            if (i == offset && found is null && !closing && i > 0 && char.IsWhiteSpace(text[i - 1]))
                found = new Caret(Place.Attribute, offset, name, "", open, written);
            if (found is not null)
                return found;
            if (offset <= i)
                return nowhere;

            if (closing)
            {
                var last = open.LastIndexOf(name);
                if (last >= 0)
                    open.RemoveRange(last, open.Count - last);
            }
            else if (!selfClosing && i < text.Length && text[i] == '>')
            {
                open.Add(name);
            }

            at = i < text.Length && text[i] == '>' ? i + 1 : i;
        }
    }

    private static bool IsNamePart(char c) => char.IsLetterOrDigit(c) || c is '_' or '.' or ':' or '-';

    [GeneratedRegex("""\bxmlns(?::(\w+))?\s*=\s*["']([^"'<]*)["']""")]
    private static partial Regex Namespaces();

    [GeneratedRegex("""\bx:Key\s*=\s*["']([^"'<{]*)["']""")]
    private static partial Regex Keys();

    private enum Place { Nowhere, Element, EndTag, Attribute, Value }

    private sealed record Caret(
        Place Place, int Start, string Element, string Attribute, List<string> Open, HashSet<string> Written);
}
