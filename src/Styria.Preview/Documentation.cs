using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Styria.Preview;

/// <summary>This class reads the XML documentation that sits beside an assembly.</summary>
/// <remarks>It reads the summaries, where there are any.</remarks>
internal static class Documentation
{
    private static readonly ConcurrentDictionary<Assembly, Dictionary<string, XElement>> Files = new();

    public static string? Property(Type declaring, string name) =>
        Summary(declaring, $"P:{declaring.FullName}.{name}")
        ?? Summary(declaring, $"F:{declaring.FullName}.{name}Property");

    public static string? Event(Type declaring, string name) => Summary(declaring, $"E:{declaring.FullName}.{name}");

    private static string? Summary(Type type, string member)
    {
        if (!Files.GetOrAdd(type.Assembly, Read).TryGetValue(member, out var element)
            || element.Element("summary") is not { } summary)
            return null;

        var text = new StringBuilder();
        foreach (var node in summary.DescendantNodes())
        {
            if (node is XText words)
                text.Append(words.Value);
            else if (node is XElement reference && (reference.Attribute("cref") ?? reference.Attribute("langword")
                ?? reference.Attribute("name")) is { } target && !reference.Nodes().Any())
                text.Append(target.Value[(target.Value.LastIndexOf('.') + 1)..]);
        }

        var result = string.Join(' ', text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        // "Defines the X property" says nothing the name doesn't.
        return result.Length == 0 || result.StartsWith("Defines the ", StringComparison.Ordinal) ? null : result;
    }

    private static Dictionary<string, XElement> Read(Assembly assembly)
    {
        try
        {
            if (assembly.Location.Length == 0)
                return [];
            var path = Path.ChangeExtension(assembly.Location, ".xml");
            if (!File.Exists(path))
                return [];
            return XDocument.Load(path).Descendants("member")
                .Where(m => m.Attribute("name") is not null)
                .DistinctBy(m => m.Attribute("name")!.Value)
                .ToDictionary(m => m.Attribute("name")!.Value);
        }
        catch (Exception e) when (e is IOException or XmlException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
