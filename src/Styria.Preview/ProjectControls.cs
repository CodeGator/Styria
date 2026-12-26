using System.Reflection;
using Styria.Model;
using Avalonia.Controls;
using Avalonia.Metadata;

namespace Styria.Preview;

// The controls of the project and its libraries that can be added.
public sealed partial class XamlPreview
{
    /// <summary>This method lists the controls that can be put on a form from the project.</summary>
    /// <param name="exceptClass">The class being edited, which can't go inside itself.</param>
    /// <param name="project">The project.</param>
    /// <returns>The controls.</returns>
    /// <remarks>It includes the projects it refers to and the packages it refers to.</remarks>
    public static IReadOnlyList<PaletteItem> ProjectPalette(ProjectContext project, string? exceptClass)
    {
        var found = new List<PaletteItem>();
        foreach (var assembly in project.OwnAssemblies)
        {
            var from = assembly == project.Assembly ? null : assembly.GetName().Name;
            found.AddRange(ControlsIn(assembly).Where(t => t.FullName != exceptClass)
                .Select(t => new PaletteItem(t.Name, $"<{t.Name} />", t.Namespace, from,
                    typeof(UserControl).IsAssignableFrom(t))));
        }

        foreach (var (package, assembly) in project.PackageAssemblies)
        {
            var name = assembly.GetName().Name!;
            // Only Avalonia's own libraries are looked in for names written without a prefix.
            var among = name.StartsWith("Avalonia.", StringComparison.Ordinal)
                ? assembly.GetCustomAttributes<XmlnsDefinitionAttribute>()
                    .Where(a => a.XmlNamespace == AvaloniaNamespace).Select(a => a.ClrNamespace).ToHashSet()
                : [];
            found.AddRange(ControlsIn(assembly).Select(t => new PaletteItem(
                t.Name, $"<{t.Name} />", t.Namespace, name, false, package, among.Contains(t.Namespace!))));
        }

        return found.OrderBy(i => i.Library, StringComparer.Ordinal).ThenBy(i => i.Name, StringComparer.Ordinal)
            .ThenBy(i => i.Space, StringComparer.Ordinal).ToList();
    }

    /// <summary>This method writes the XAML to insert for a control.</summary>
    /// <param name="document">The document.</param>
    /// <param name="item">The control.</param>
    /// <returns>The XAML.</returns>
    /// <remarks>
    /// For a control of a project's own, the root is given a prefix for its namespace if it has none
    /// yet.
    /// </remarks>
    public static string Written(XamlDocument document, PaletteItem item)
    {
        if (item.Space is not { } space || item.Unprefixed)
            return item.Xaml;

        var declared = document.Elements[0].Attributes
            .Where(a => a.Name.StartsWith("xmlns:", StringComparison.Ordinal))
            .ToDictionary(a => a.Name["xmlns:".Length..], a => a.Value);
        var prefix = declared.FirstOrDefault(d => Names(d.Value, space, item.Assembly)).Key;
        if (prefix is null)
        {
            var last = space[(space.LastIndexOf('.') + 1)..].ToLowerInvariant();
            prefix = declared.ContainsKey("local") ? last : "local";
            for (var i = 2; declared.ContainsKey(prefix); i++)
                prefix = last + i;
            // using: searches every assembly, which the form naming one doesn't manage for a library.
            document.SetAttribute(0, "xmlns:" + prefix, $"using:{space}");
        }

        return $"<{prefix}:{item.Name} />";
    }

    private static IEnumerable<Type> ControlsIn(Assembly assembly)
    {
        try
        {
            return assembly.GetExportedTypes()
                .Where(t => !t.IsAbstract && !t.IsGenericTypeDefinition && !t.IsNested && t.Namespace is not null
                    && typeof(Control).IsAssignableFrom(t) && !typeof(TopLevel).IsAssignableFrom(t)
                    && t.GetConstructor(Type.EmptyTypes) is not null && !t.IsDefined(typeof(ObsoleteAttribute)))
                .ToList();
        }
        catch (Exception e) when (e is ReflectionTypeLoadException or FileNotFoundException or FileLoadException
            or TypeLoadException)
        {
            return [];
        }
    }

    private static bool Names(string uri, string space, string? assembly)
    {
        var own = assembly is null;
        if (uri == $"using:{space}")
            return true;
        var parts = uri.Split(';');
        return parts[0] == $"clr-namespace:{space}"
            && (parts.Length == 1 ? own : parts[1] == $"assembly={assembly}");
    }
}
