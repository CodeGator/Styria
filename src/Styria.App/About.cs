using System.Reflection;
using System.Xml.Linq;

namespace Styria.App;

/// <summary>This record describes someone credited in the About window.</summary>
/// <param name="Name">The person's name.</param>
/// <param name="Url">A link for the name, or null.</param>
/// <param name="Handle">A handle shown beside the name, or null.</param>
/// <param name="HandleUrl">A link for the handle, or null.</param>
/// <param name="Role">What the person did.</param>
/// <remarks>
/// It holds the person's name, a link for the name or for a handle beside it, and what they did.
/// </remarks>
public sealed record Credit(string Name, string? Url, string? Handle, string? HandleUrl, string Role)
{
    /// <summary>This property gets the text shown for a person, preferring their handle.</summary>
    public string Shown => Handle ?? Name;

    /// <summary>This property gets the tip shown when the pointer rests on a person.</summary>
    public string About => Handle is null ? Role : $"{Name}: {Role}";
}

/// <summary>This record describes an open-source package the program is made from.</summary>
/// <param name="Name">The package's name.</param>
/// <param name="Version">The package's version.</param>
/// <param name="License">The name of the license.</param>
/// <param name="Link">A link to the package's page.</param>
/// <param name="Description">What the package is for.</param>
/// <param name="Text">The full text of the license.</param>
public sealed record Component(string Name, string Version, string License, string Link, string Description, string Text);

/// <summary>This class reads what the About window shows, from files built into the program.</summary>
public static partial class About
{
    /// <summary>This method reads the text of a file built into the program.</summary>
    /// <param name="name">The resource name of the file.</param>
    /// <returns>The file's text, or null if there is no such file.</returns>
    public static string? Built(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null)
            return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>This method reads a list of contributors, grouped under headings.</summary>
    /// <param name="text">The text of the list.</param>
    /// <returns>The groups, in the order they were written.</returns>
    /// <remarks>
    /// Each group has its people from A to Z. A group starts at a "## " heading. Lines in comments, and
    /// lines in no known form, are passed over.
    /// </remarks>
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

    /// <summary>This method lists the open-source packages the program is made from, from A to Z.</summary>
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

    [System.Text.RegularExpressions.GeneratedRegex(
        @"^- \*\*(\[(?<linked>[^\]]+)\]\((?<url>[^)]+)\)|(?<name>[^*\[]+))\*\*( \(\[(?<handle>[^\]]+)\]\((?<handleUrl>[^)]+)\)\))?: (?<role>.+)$")]
    private static partial System.Text.RegularExpressions.Regex CreditLine();
}
