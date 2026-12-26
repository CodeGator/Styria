using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Language.Xml;

namespace Styria.Model;

/// <summary>This class holds a XAML file as its own text.</summary>
/// <remarks>
/// An edit replaces only the characters it has to, so comments, layout, and anything the designer
/// doesn't understand stay as they were.
/// </remarks>
public sealed class XamlDocument
{
    /// <summary>This constant is the largest file that is read, in bytes.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;
    /// <summary>This constant is the deepest nesting of elements that is read.</summary>
    public const int MaxDepth = 128;

    private readonly Encoding _encoding;
    private readonly bool _hasPreamble;

    private const double Step = 10;

    /// <summary>This property gets the text of the file, as it now is.</summary>
    public string Text { get; private set; }

    /// <summary>This property lists all elements in document order.</summary>
    /// <remarks>The first is the root.</remarks>
    public IReadOnlyList<XamlElement> Elements { get; private set; }

    private string Newline => Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    private XamlDocument(string text, Encoding encoding, bool hasPreamble)
    {
        _encoding = encoding;
        _hasPreamble = hasPreamble;
        Elements = Parse(text);
        Text = text;
    }

    /// <summary>This method reads a file's bytes.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The document that was read.</returns>
    /// <exception cref="InvalidDataException">The file is too large, badly encoded or not sound XML.</exception>
    public static XamlDocument FromBytes(byte[] bytes)
    {
        var (text, encoding, hasPreamble) = Decode(bytes);
        return new XamlDocument(text, encoding, hasPreamble);
    }

    /// <summary>This method makes a stand-in for a file that can't be loaded.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The stand-in document and the text to mend.</returns>
    /// <exception cref="InvalidDataException">The file is too large or badly encoded.</exception>
    /// <remarks>
    /// It gives the file's text, to be mended, and a document that writes text back in the file's own
    /// encoding.
    /// </remarks>
    public static (XamlDocument StandIn, string Text) Unloadable(byte[] bytes)
    {
        var (text, encoding, hasPreamble) = Decode(bytes);
        return (new XamlDocument("<Panel xmlns=\"https://github.com/avaloniaui\" />", encoding, hasPreamble), text);
    }

    /// <summary>This method gives the bytes to save, in the encoding the file was read with.</summary>
    /// <returns>The bytes to save.</returns>
    public byte[] ToBytes() => Encode(Text);

    /// <summary>This method turns other text into this file's bytes.</summary>
    /// <param name="text">The text to encode.</param>
    /// <returns>The bytes.</returns>
    /// <remarks>It suits text typed that doesn't parse yet.</remarks>
    public byte[] Encode(string text)
    {
        var preamble = _hasPreamble ? _encoding.Preamble : [];
        return [.. preamble, .. _encoding.GetBytes(text)];
    }

    /// <summary>This method changes an attribute's value, or adds the attribute after the last one.</summary>
    /// <param name="elementId">The id of the element.</param>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The new value.</param>
    /// <exception cref="InvalidDataException">The result would not be sound XML.</exception>
    public void SetAttribute(int elementId, string name, string value)
    {
        var element = Elements[elementId];
        var attribute = element.Attributes.FirstOrDefault(a => a.Name == name);
        string text;
        if (attribute is null)
        {
            try
            {
                XmlConvert.VerifyName(name);
            }
            catch (Exception e) when (e is XmlException or ArgumentException)
            {
                throw new InvalidDataException($"'{name}' is not an attribute name.", e);
            }

            var at = element.Attributes.Count > 0 ? element.Attributes[^1].End : element.NameEnd;
            text = Text.Insert(at, $" {name}=\"{Escape(value, '"')}\"");
        }
        else
        {
            if (attribute.Value == value)
                return;
            var quote = Text[attribute.ValueStart - 1];
            text = string.Concat(
                Text.AsSpan(0, attribute.ValueStart),
                Escape(value, quote),
                Text.AsSpan(attribute.ValueStart + attribute.ValueLength));
        }

        // Parse first: a refused edit must leave the document as it was.
        Elements = Parse(text);
        Text = text;
    }

    /// <summary>This method writes a new element inside another.</summary>
    /// <param name="parentId">The id of the containing element.</param>
    /// <param name="xml">The XAML of the new element.</param>
    /// <param name="afterId">The id of the child to go after, or null to go last.</param>
    /// <returns>The new element's id.</returns>
    /// <exception cref="InvalidDataException">The result would not be sound XML.</exception>
    /// <remarks>
    /// It goes after one of the children, or else last. Only the new lines are added, indented like
    /// their neighbours.
    /// </remarks>
    public int Insert(int parentId, string xml, int? afterId = null)
    {
        var parent = Elements[parentId];
        var newline = Newline;
        var parentIndent = IndentOf(parent.Start);
        var childIndent = ChildIndent(parentId);

        int at;
        string text;
        if (afterId is { } sibling)
        {
            if (Elements[sibling].ParentId != parentId)
                throw new ArgumentException("Not a child of that element.", nameof(afterId));
            at = Elements[sibling].End;
            text = Text.Insert(at, newline + childIndent + xml);
            at += newline.Length + childIndent.Length;
        }
        else if (parent.EndTagStart is not { } endTag)
        {
            // <Panel /> becomes <Panel> and </Panel> around the new element.
            var slash = parent.End - 2;
            var from = slash;
            while (char.IsWhiteSpace(Text[from - 1]))
                from--;
            var opening = ">" + newline + childIndent;
            text = string.Concat(Text.AsSpan(0, from),
                opening + xml + newline + parentIndent + $"</{parent.Name}>",
                Text.AsSpan(parent.End));
            at = from + opening.Length;
        }
        else if (StartsLine(endTag))
        {
            var line = LineStart(endTag);
            text = Text.Insert(line, childIndent + xml + newline);
            at = line + childIndent.Length;
        }
        else
        {
            text = Text.Insert(endTag, newline + childIndent + xml + newline + parentIndent);
            at = endTag + newline.Length + childIndent.Length;
        }

        Elements = Parse(text);
        Text = text;
        return Elements.First(e => e.Start == at).Id;
    }

    /// <summary>This method gives an element as it is written, with its own indentation taken off.</summary>
    /// <param name="elementId">The id of the element.</param>
    /// <returns>The element, as written.</returns>
    public string Fragment(int elementId)
    {
        var element = Elements[elementId];
        var text = Text[element.Start..element.End];
        return Reindent(text, IndentOf(element.Start), "", Quoted(text));
    }

    /// <summary>This method splits XAML into the elements side by side in it.</summary>
    /// <param name="xml">The XAML text.</param>
    /// <returns>The elements, as written.</returns>
    /// <remarks>
    /// That is what several copied controls make. What can't be read that way is given back whole.
    /// </remarks>
    public static IReadOnlyList<string> Split(string xml)
    {
        // Prefixes are declared elsewhere; any stand-in lets the text be read.
        var prefixes = Regex.Matches(xml, @"[<\s]([A-Za-z_][\w.-]*):[A-Za-z_]")
            .Select(m => m.Groups[1].Value)
            .Where(p => p is not ("xmlns" or "xml") && !xml.Contains($"xmlns:{p}=", StringComparison.Ordinal))
            .Distinct();
        var declarations = string.Concat(prefixes.Select(p => $" xmlns:{p}=\"urn:{p}\""));
        try
        {
            var whole = FromBytes(Encoding.UTF8.GetBytes($"<r{declarations}>\n{xml}\n</r>"));
            var parts = whole.Elements.Where(e => e.ParentId == 0).Select(e => whole.Fragment(e.Id)).ToList();
            return parts.Count > 1 ? parts : [xml];
        }
        catch (InvalidDataException)
        {
            return [xml];
        }
    }

    /// <summary>This method writes a copied element inside another, as Insert does.</summary>
    /// <param name="parentId">The id of the containing element.</param>
    /// <param name="fragment">The XAML of the copied element.</param>
    /// <param name="afterId">The id of the child to go after, or null to go last.</param>
    /// <returns>The new element's id.</returns>
    /// <exception cref="InvalidDataException">The result would not be sound XML.</exception>
    /// <remarks>
    /// It is indented to suit, names already taken are numbered, and it is moved off anything it would
    /// hide.
    /// </remarks>
    public int Paste(int parentId, string fragment, int? afterId = null)
    {
        fragment = fragment.Replace("\r\n", "\n").Replace("\n", Newline);
        var hides = Elements.Any(e => e.ParentId == parentId && Fragment(e.Id) == fragment);
        var (text, elements) = (Text, Elements);
        try
        {
            var id = Insert(parentId, Reindent(fragment, "", ChildIndent(parentId), Quoted(fragment)), afterId);
            Renumber(id);
            var parent = Elements[parentId].LocalName;
            if (parent == "Canvas")
            {
                Shift(id, "Canvas.Left");
                Shift(id, "Canvas.Top");
            }
            else if (hides && parent is "Grid" or "Panel")
            {
                ShiftMargin(id);
            }

            return id;
        }
        catch
        {
            (Text, Elements) = (text, elements);
            throw;
        }
    }

    /// <summary>This method writes a new element as a given child of another.</summary>
    /// <param name="parentId">The id of the containing element.</param>
    /// <param name="index">The place among its element children, counting from zero.</param>
    /// <param name="xml">The XAML of the new element.</param>
    /// <returns>The new element's id.</returns>
    /// <remarks>
    /// The index counts element children from zero. A comment above an element stays with it.
    /// </remarks>
    public int InsertAt(int parentId, int index, string xml)
    {
        var children = Elements.Where(e => e.ParentId == parentId).ToList();
        if (index >= children.Count)
            return Insert(parentId, xml);
        if (index > 0)
            return Insert(parentId, xml, children[index - 1].Id);

        // First: straight after the parent's start tag.
        var parent = Elements[parentId];
        var at = parent.Attributes.Count > 0 ? parent.Attributes[^1].End : parent.NameEnd;
        at = Text.IndexOf('>', at) + 1;
        var lead = Newline + ChildIndent(parentId);
        var text = Text.Insert(at, lead + xml);
        Elements = Parse(text);
        Text = text;
        return Elements.First(e => e.Start == at + lead.Length).Id;
    }

    /// <summary>This method moves an element, as it is written, to be a given child of another.</summary>
    /// <param name="elementId">The id of the element to move.</param>
    /// <param name="parentId">The id of the new containing element.</param>
    /// <param name="index">The place among its element children, counting from zero.</param>
    /// <returns>The element's new id.</returns>
    /// <exception cref="InvalidOperationException">It is the root, or would go inside itself.</exception>
    /// <remarks>The index counts the new parent's element children without the one being moved.</remarks>
    public int Move(int elementId, int parentId, int index)
    {
        var element = Elements[elementId];
        if (element.ParentId is not { } from)
            throw new InvalidOperationException("The root element can't be moved.");
        var subtree = 1 + Elements.Count(e => e.Id > elementId && e.Start < element.End);
        if (parentId >= elementId && parentId < elementId + subtree)
            throw new InvalidOperationException("An element can't go inside itself.");
        if (parentId == from && index == Elements.Count(e => e.ParentId == from && e.Id < elementId))
            return elementId;

        var indent = IndentOf(element.Start);
        var fragment = Text[element.Start..element.End];
        // Line breaks inside attribute values belong to the value, so those lines aren't re-indented.
        var values = Elements.Skip(elementId).Take(subtree).SelectMany(e => e.Attributes)
            .Select(a => (Start: a.ValueStart - element.Start, End: a.End - element.Start))
            .ToList();

        var (text, elements) = (Text, Elements);
        try
        {
            Delete(elementId);
            var target = parentId > elementId ? parentId - subtree : parentId;
            var newIndent = ChildIndent(target);
            return InsertAt(target, index, Reindent(fragment, indent, newIndent, values));
        }
        catch
        {
            (Text, Elements) = (text, elements);
            throw;
        }
    }

    /// <summary>This method removes an element and what is in it.</summary>
    /// <param name="elementId">The id of the element.</param>
    /// <exception cref="InvalidOperationException">It is the root.</exception>
    /// <remarks>It removes the lines too, if the element had them to itself.</remarks>
    public void Delete(int elementId)
    {
        var element = Elements[elementId];
        if (element.ParentId is null)
            throw new InvalidOperationException("The root element can't be deleted.");

        var (start, end) = (element.Start, element.End);
        var after = end;
        while (after < Text.Length && Text[after] is ' ' or '\t')
            after++;
        if (StartsLine(start) && (after == Text.Length || Text[after] is '\r' or '\n'))
        {
            start = LineStart(start);
            end = after;
            if (end < Text.Length && Text[end] == '\r')
                end++;
            if (end < Text.Length && Text[end] == '\n')
                end++;
        }

        var text = Text.Remove(start, end - start);
        Elements = Parse(text);
        Text = text;
    }

    /// <summary>This method takes an attribute out, with the white space before it.</summary>
    /// <param name="elementId">The id of the element.</param>
    /// <param name="name">The name of the attribute.</param>
    public void RemoveAttribute(int elementId, string name)
    {
        if (Elements[elementId].Attributes.FirstOrDefault(a => a.Name == name) is not { } attribute)
            return;
        var start = attribute.Start;
        while (char.IsWhiteSpace(Text[start - 1]))
            start--;
        var text = Text.Remove(start, attribute.End - start);
        Elements = Parse(text);
        Text = text;
    }

    private static (string Text, Encoding Encoding, bool HasPreamble) Decode(byte[] bytes)
    {
        if (bytes.Length > MaxBytes)
            throw new InvalidDataException("The file is too large.");

        Encoding encoding = bytes switch
        {
            [0xFF, 0xFE, ..] => new UnicodeEncoding(false, true, true),
            [0xFE, 0xFF, ..] => new UnicodeEncoding(true, true, true),
            _ => new UTF8Encoding(true, true),
        };
        var preamble = encoding.Preamble;
        var hasPreamble = bytes.AsSpan().StartsWith(preamble);

        string text;
        try
        {
            text = encoding.GetString(bytes.AsSpan(hasPreamble ? preamble.Length : 0));
        }
        catch (DecoderFallbackException e)
        {
            throw new InvalidDataException("The file is not valid UTF-8 or UTF-16.", e);
        }

        return (text, encoding, hasPreamble);
    }

    private static List<(int Start, int End)> Quoted(string fragment) =>
        Regex.Matches(fragment, "=\\s*(\"[^\"]*\"|'[^']*')")
            .Select(m => (m.Groups[1].Index, m.Index + m.Length))
            .ToList();

    private void Renumber(int root)
    {
        static bool Names(XamlAttribute a) => a.Name is "Name" or "x:Name";
        var end = Elements[root].End;
        var within = Elements.Skip(root).TakeWhile(e => e.Start < end).Select(e => e.Id).ToList();
        var taken = Elements.Where(e => !within.Contains(e.Id))
            .SelectMany(e => e.Attributes).Where(Names).Select(a => a.Value).ToHashSet();
        foreach (var id in within)
        {
            foreach (var name in Elements[id].Attributes.Where(Names).ToList())
            {
                if (!taken.Contains(name.Value))
                    continue;
                var stem = name.Value.TrimEnd("0123456789".ToCharArray());
                var number = 2;
                while (taken.Contains(stem + number))
                    number++;
                SetAttribute(id, name.Name, stem + number);
                taken.Add(stem + number);
            }
        }
    }

    private void Shift(int id, string name)
    {
        var written = Elements[id].Attributes.FirstOrDefault(a => a.Name == name)?.Value;
        double at = 0;
        // A binding or resource is left as it is.
        if (written is null || double.TryParse(written, CultureInfo.InvariantCulture, out at))
            SetAttribute(id, name, (at + Step).ToString(CultureInfo.InvariantCulture));
    }

    private void ShiftMargin(int id)
    {
        var written = Elements[id].Attributes.FirstOrDefault(a => a.Name == "Margin")?.Value ?? "0";
        var parts = written.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        var sides = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], CultureInfo.InvariantCulture, out sides[i]))
                return;
        }

        double[] all = sides.Length switch
        {
            1 => [sides[0], sides[0], sides[0], sides[0]],
            2 => [sides[0], sides[1], sides[0], sides[1]],
            4 => sides,
            _ => [],
        };
        if (all.Length == 0)
            return;
        all[0] += Step;
        all[1] += Step;
        SetAttribute(id, "Margin", string.Join(",", all.Select(s => s.ToString(CultureInfo.InvariantCulture))));
    }

    private static string Reindent(string fragment, string from, string to, List<(int Start, int End)> values)
    {
        var result = new StringBuilder(fragment.Length);
        for (var i = 0; i < fragment.Length; i++)
        {
            result.Append(fragment[i]);
            if (fragment[i] == '\n' && !values.Any(v => i >= v.Start && i < v.End)
                && string.CompareOrdinal(fragment, i + 1, from, 0, from.Length) == 0)
            {
                result.Append(to);
                i += from.Length;
            }
        }

        return result.ToString();
    }

    /// <summary>This method works out the indentation a child of an element gets.</summary>
    /// <param name="parentId">The id of the containing element.</param>
    /// <returns>The indentation.</returns>
    private string ChildIndent(int parentId)
    {
        var lastChild = Elements.LastOrDefault(e => e.ParentId == parentId);
        return lastChild is not null && StartsLine(lastChild.Start)
            ? IndentOf(lastChild.Start)
            : IndentOf(Elements[parentId].Start) + IndentUnit();
    }

    private int LineStart(int position) =>
        position == 0 ? 0 : Text.LastIndexOfAny(['\r', '\n'], position - 1) + 1;

    private bool StartsLine(int position) =>
        Text.AsSpan(LineStart(position), position - LineStart(position)).IsWhiteSpace();

    private string IndentOf(int position)
    {
        var start = LineStart(position);
        var end = start;
        while (end < Text.Length && Text[end] is ' ' or '\t')
            end++;
        return Text[start..end];
    }

    /// <summary>This method works out one level of the file's own indentation, or two spaces.</summary>
    /// <returns>The indentation.</returns>
    private string IndentUnit()
    {
        foreach (var child in Elements)
        {
            if (child.ParentId is not { } id || !StartsLine(child.Start) || !StartsLine(Elements[id].Start))
                continue;
            var (inner, outer) = (IndentOf(child.Start), IndentOf(Elements[id].Start));
            if (inner.Length > outer.Length && inner.StartsWith(outer, StringComparison.Ordinal))
                return inner[outer.Length..];
        }

        return "  ";
    }

    private static string Escape(string value, char quote)
    {
        var result = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            result.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '"' when quote == '"' => "&quot;",
                '\'' when quote == '\'' => "&apos;",
                '\r' => "&#xD;",
                '\n' => "&#xA;",
                '\t' => "&#x9;",
                _ => c.ToString(),
            });
        }

        return result.ToString();
    }

    /// <summary>This method reads the text into elements.</summary>
    /// <param name="text">The text of the file.</param>
    /// <returns>The elements, in document order.</returns>
    /// <remarks>
    /// System.Xml decides whether the text is sound and what it says (it refuses DTDs). The full-
    /// fidelity parser only says where things are.
    /// </remarks>
    private static List<XamlElement> Parse(string text)
    {
        var facts = Check(text);
        var nodes = new List<IXmlElementSyntax>(facts.Count);
        var pending = new Stack<IXmlElementSyntax>();
        // After a leading comment the parser wraps the root in nameless elements.
        var root = Parser.ParseText(text).Body as IXmlElementSyntax;
        while (root is not null && (root.Name is null || root.Name.Span.Length == 0))
            root = root.Elements.FirstOrDefault();
        if (root is not null)
            pending.Push(root);
        while (pending.TryPop(out var node))
        {
            nodes.Add(node);
            foreach (var child in node.Elements.Reverse())
                pending.Push(child);
        }

        if (nodes.Count != facts.Count)
            throw new InvalidDataException("The file could not be read reliably.");

        var lineStarts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')))
                lineStarts.Add(i + 1);
        }

        var elements = new List<XamlElement>(nodes.Count);
        for (var id = 0; id < nodes.Count; id++)
        {
            var (node, fact) = (nodes[id], facts[id]);
            var name = node.Name;
            var found = lineStarts.BinarySearch(name.Start);
            var line = found >= 0 ? found : ~found - 1;

            var attributes = new List<XamlAttribute>();
            foreach (var syntax in node.Attributes)
            {
                // The parser counts the white space before a name on a new line as part of it.
                var start = syntax.NameNode.Start;
                while (char.IsWhiteSpace(text[start]))
                    start++;
                var attributeName = text[start..syntax.NameNode.Span.End].TrimEnd();
                var quoted = syntax.ValueNode.Span;
                if (!fact.Attributes.TryGetValue(attributeName, out var known) || quoted.Length < 2)
                    throw new InvalidDataException("The file could not be read reliably.");
                attributes.Add(new XamlAttribute(attributeName, known.NamespaceUri, known.Value,
                    start, quoted.Start + 1, quoted.Length - 2));
            }

            if (attributes.Count != fact.Attributes.Count
                || text[name.Start..name.Span.End] != fact.Name)
                throw new InvalidDataException("The file could not be read reliably.");

            // Find where the start tag closes, and from that where the element ends.
            var close = attributes.Count > 0 ? attributes[^1].End : name.Span.End;
            while (close < text.Length && char.IsWhiteSpace(text[close]))
                close++;
            var opening = name.Start - 1;
            int end;
            int? endTagStart = null;
            if (string.CompareOrdinal(text, close, "/>", 0, 2) == 0)
            {
                end = close + 2;
            }
            else
            {
                var tag = node is XmlElementSyntax { EndTag: { } closing } ? text.IndexOf('<', closing.Start) : -1;
                if (tag < 0 || string.CompareOrdinal(text, tag, $"</{fact.Name}", 0, fact.Name.Length + 2) != 0)
                    throw new InvalidDataException("The file could not be read reliably.");
                endTagStart = tag;
                end = text.IndexOf('>', tag) + 1;
            }

            if (text[opening] != '<')
                throw new InvalidDataException("The file could not be read reliably.");

            elements.Add(new XamlElement(id, fact.ParentId, fact.Name, fact.LocalName, fact.NamespaceUri,
                line + 1, name.Start - lineStarts[line] + 1, name.Span.End, attributes,
                opening, end, endTagStart, fact.HasText));
        }

        return elements;
    }

    private static List<Checked> Check(string text)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var result = new List<Checked>();
        var open = new Stack<int>();
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    open.Pop();
                    continue;
                }

                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && open.TryPeek(out var holder))
                    result[holder].HasText = true;

                if (reader.NodeType != XmlNodeType.Element)
                    continue;
                if (open.Count >= MaxDepth)
                    throw new InvalidDataException("The file is nested too deeply.");

                var name = reader.Name;
                var localName = reader.LocalName;
                var namespaceUri = reader.NamespaceURI;
                var empty = reader.IsEmptyElement;
                var attributes = new Dictionary<string, (string, string)>();
                while (reader.MoveToNextAttribute())
                    attributes[reader.Name] = (reader.Prefix.Length == 0 ? "" : reader.NamespaceURI, reader.Value);

                result.Add(new Checked(name, localName, namespaceUri,
                    open.TryPeek(out var parent) ? parent : null, attributes));
                if (!empty)
                    open.Push(result.Count - 1);
            }
        }
        catch (XmlException e)
        {
            throw new InvalidDataException(e.Message, e);
        }

        return result;
    }

    private sealed record Checked(string Name, string LocalName, string NamespaceUri, int? ParentId,
        Dictionary<string, (string NamespaceUri, string Value)> Attributes)
    {
        public bool HasText { get; set; }
    }
}
