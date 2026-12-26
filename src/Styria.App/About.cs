using System.Reflection;
using System.Xml.Linq;

namespace Styria.App;

/// <summary>Someone credited: the name, a link for it or for a handle beside it, and what they did.</summary>
/// <param name="Name">The person's name.</param>
/// <param name="Url">A link for the name, or null.</param>
/// <param name="Handle">A handle shown beside the name, or null.</param>
/// <param name="HandleUrl">A link for the handle, or null.</param>
/// <param name="Role">What the person did.</param>
public sealed record Credit(string Name, string? Url, string? Handle, string? HandleUrl, string Role)
{
    /// <summary>What is shown: the handle where there is one, or else the name.</summary>
    public string Shown => Handle ?? Name;

    /// <summary>What pointing at it says.</summary>
    public string About => Handle is null ? Role : $"{Name}: {Role}";
}

/// <summary>An open-source package the program is made from.</summary>
/// <param name="Name">The package's name.</param>
/// <param name="Version">The package's version.</param>
/// <param name="License">The name of the license.</param>
/// <param name="Link">A link to the package's page.</param>
/// <param name="Description">What the package is for.</param>
/// <param name="Text">The full text of the license.</param>
public sealed record Component(string Name, string Version, string License, string Link, string Description, string Text);

/// <summary>What the About window says, as it was built into the program.</summary>
public static partial class About
{
    /// <summary>Reads a file built into the program.</summary>
    /// <param name="name">The name the file was built in under.</param>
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
    /// <param name="text">The text of the list.</param>
    /// <returns>The groups, in the order they were written.</returns>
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

    /// <summary>The open-source packages the program is made from, from A to Z.</summary>
    /// <returns>The packages.</returns>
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
