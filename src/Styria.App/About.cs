using System.Reflection;
using System.Xml.Linq;

namespace Styria.App;

/// <summary>Someone credited: the name, a link for it or for a handle beside it, and what they did.</summary>
public sealed record Credit(string Name, string? Url, string? Handle, string? HandleUrl, string Role)
{
    /// <summary>What is shown: the handle where there is one, or else the name.</summary>
    public string Shown => Handle ?? Name;

    /// <summary>What pointing at it says.</summary>
    public string About => Handle is null ? Role : $"{Name}: {Role}";
}

/// <summary>An open-source package the program is made from.</summary>
public sealed record Component(string Name, string Version, string License, string Link, string Description, string Text);

/// <summary>What the About window says, as it was built into the program.</summary>
public static partial class About
{
    /// <returns>A file built into the program, or null if there was none to build in.</returns>
    public static string? Built(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null)
            return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The groups of a list of contributors, each with its people from A to Z. A group starts at
    /// a "## " heading; lines in comments, and lines in no form known, are passed over.
    /// </summary>
    public static IReadOnlyList<(string Heading, IReadOnlyList<Credit> People)> Credits(string text)
    {
        var groups = new List<(string Heading, List<Credit> People)>();
        var comment = false;
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd()))
        {
            comment |= line.StartsWith("<!--", StringComparison.Ordinal);
            if (comment)
                comment = !line.EndsWith("-->", StringComparison.Ordinal);
            else if (line.StartsWith("## ", StringComparison.Ordinal))
                groups.Add((line[3..], []));
            else if (CreditLine().Match(line) is { Success: true } match && groups.Count > 0)
            {
                string? Part(string name) => match.Groups[name] is { Success: true } g ? g.Value : null;
                groups[^1].People.Add(new Credit(Part("linked") ?? Part("name")!, Part("url"),
                    Part("handle"), Part("handleUrl"), Part("role")!.Trim()));
            }
        }

        return groups.Select(g => (g.Heading, (IReadOnlyList<Credit>)g.People
            .OrderBy(p => p.Shown.TrimStart('@'), StringComparer.OrdinalIgnoreCase).ToList())).ToList();
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^- \*\*(\[(?<linked>[^\]]+)\]\((?<url>[^)]+)\)|(?<name>[^*\[]+))\*\*( \(\[(?<handle>[^\]]+)\]\((?<handleUrl>[^)]+)\)\))?: (?<role>.+)$")]
    private static partial System.Text.RegularExpressions.Regex CreditLine();

    public static IReadOnlyList<Component> Components()
    {
        var found = Built("components.xml") is { } xml
            ? XDocument.Parse(xml).Root!.Elements().Select(c => new Component(
                (string)c.Attribute("name")!, (string)c.Attribute("version")!, (string)c.Attribute("license")!,
                (string)c.Attribute("link")!, (string)c.Element("description")!, (string)c.Element("text")!)).ToList()
            : [];
        // The toolbox's icons are a font carried in the program, not a package.
        using var icons = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Styria.App/Assets/Phosphor-LICENSE.txt"));
        using var reader = new StreamReader(icons);
        found.Add(new Component("Phosphor Icons", "", "MIT", "https://phosphoricons.com",
            "The icons in the toolbox.", reader.ReadToEnd()));
        return found.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
