using Avalonia.Media;
using System.Reflection;
using Styria.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Diagnostics;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Styria.Preview;

/// <summary>A drawn copy of a document, which knows the element each object came from.</summary>
public sealed partial class XamlPreview
{
    private const string AvaloniaNamespace = "https://github.com/avaloniaui";
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private Uri? _source;
    private readonly Dictionary<(int Line, int Column), int> _elements;

    private ThemeVariant? _themeAsked;

    /// <summary>The control to put on the canvas.</summary>
    public Control Root { get; private set; }

    /// <summary>The control that stands for the file's root, whose size is the design's.</summary>
    public Control Surface { get; private set; } = null!;

    private XamlPreview(XamlDocument document)
    {
        _elements = document.Elements.ToDictionary(e => (e.Line, e.Column), e => e.Id);
        Root = null!;
    }

    /// <summary>Overrides the theme the project's application asks for, or restores it.</summary>
    /// <param name="variant">The theme, or null to restore the project's own.</param>
    public void SetTheme(ThemeVariant? variant)
    {
        if (Root is ThemeVariantScope scope)
            scope.RequestedThemeVariant = variant ?? _themeAsked;
    }

    /// <summary>Loads a copy of the document. Call on the UI thread.</summary>
    /// <remarks>
    /// Loading XAML creates whatever objects it names, so only open files you trust.
    /// </remarks>
    /// <param name="document">What to draw.</param>
    /// <param name="project">The code the file belongs to, if it has any.</param>
    /// <param name="path">Where the file is, which relative paths in it need.</param>
    /// <returns>The preview.</returns>
    public static XamlPreview Load(XamlDocument document, ProjectContext? project = null, string? path = null)
    {
        var preview = new XamlPreview(document);
        // The application's own file holds what forms share, and has nothing of its own to draw.
        if (document.Elements[0] is { LocalName: "Application", NamespaceUri: AvaloniaNamespace })
        {
            preview.Root = preview.Surface = new TextBlock
            {
                Text = "This is the application's file. There is nothing to design; edit it in the XAML tab.",
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 360,
                Margin = new Thickness(24),
            };
            return preview;
        }

        var application = project?.CreateApplication();

        // StaticResource looks things up while loading, so the project's resources have to be
        // where it looks for that long. Its styles only ever go on the preview.
        var resources = application?.Resources;
        if (application is not null)
            application.Resources = new ResourceDictionary();
        var shared = Application.Current!.Resources.MergedDictionaries;
        if (resources is not null)
            shared.Add(resources);

        object loaded;
        try
        {
            var text = Prepare(document);
            loaded = AvaloniaRuntimeXamlLoader.Load(
                project is not null && path is not null
                    ? new RuntimeXamlLoaderDocument(project.AddressOf(path), text)
                    : new RuntimeXamlLoaderDocument(text),
                new RuntimeXamlLoaderConfiguration
                {
                    LocalAssembly = project?.Assembly,
                    DesignMode = true,
                    CreateSourceInfo = true,
                });
        }
        finally
        {
            if (resources is not null)
                shared.Remove(resources);
        }

        // The loader makes up the name it records for the text; the root object tells us what it is.
        preview._source = XamlSourceInfo.GetXamlSourceInfo(loaded)?.SourceUri;
        preview.Root = preview.Surface = Host(loaded, SetsBackground(document));
        preview._themeAsked = application?.RequestedThemeVariant;
        if (application is not null)
            preview.Root = Dress(preview.Root, application, resources!);
        return preview;
    }

    /// <summary>The element an object was made from, if it was made from this document.</summary>
    /// <param name="value">The object.</param>
    /// <returns>The element's id, or null.</returns>
    public int? ElementOf(object value)
    {
        var info = XamlSourceInfo.GetXamlSourceInfo(value);
        return info is not null && info.SourceUri == _source
            && _elements.TryGetValue((info.LineNumber, info.LinePosition), out var id)
            ? id
            : null;
    }

    /// <summary>The control drawn for an element, if it has one.</summary>
    /// <param name="elementId">The id of the element.</param>
    /// <returns>The control, or null.</returns>
    public Control? ControlFor(int elementId) =>
        Root.GetVisualDescendants().Prepend(Root).OfType<Control>().FirstOrDefault(c => ElementOf(c) == elementId);

    /// <summary>The topmost, innermost control from the document at a point of <see cref="Root"/>.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The control and its element's id, or null if there is none.</returns>
    public (Control Control, int ElementId)? HitTest(Point point) => HitTest(Root, point);

    /// <summary>The full name of the type an element names, if it is one of those known.</summary>
    /// <param name="namespaceUri">The element's namespace.</param>
    /// <param name="name">The element's name.</param>
    /// <returns>The full name, or null.</returns>
    public static string? TypeName(string namespaceUri, string name) => FindType(namespaceUri, name)?.FullName;

    /// <summary>
    /// Blanks what only works inside the program the file belongs to: the code-behind class and
    /// event handlers. Spaces take their place, so every element keeps its line and column.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The text to load.</returns>
    internal static string Prepare(XamlDocument document)
    {
        var text = document.Text.ToCharArray();
        foreach (var element in document.Elements)
        {
            foreach (var attribute in element.Attributes)
            {
                var isClass = attribute.NamespaceUri == XamlNamespace
                    && (attribute.Name.EndsWith(":Class", StringComparison.Ordinal)
                        || attribute.Name.EndsWith(":ClassModifier", StringComparison.Ordinal));
                if (!isClass && !IsEvent(element, attribute))
                    continue;

                for (var i = attribute.Start; i < attribute.End; i++)
                {
                    if (text[i] is not ('\r' or '\n'))
                        text[i] = ' ';
                }
            }
        }

        return new string(text);
    }

    /// <summary>Puts the preview in a box that has what the project's application would give it.</summary>
    /// <param name="content">What the preview shows.</param>
    /// <param name="application">The project's application.</param>
    /// <param name="resources">The resources to give it.</param>
    /// <returns>The box.</returns>
    private static Control Dress(Control content, Application application, IResourceDictionary resources)
    {
        var box = new Border { Child = content, Resources = resources };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable("SystemRegionBrush"));

        var styles = application.Styles.ToList();
        application.Styles.Clear();
        box.Styles.AddRange(styles);
        var templates = application.DataTemplates.ToList();
        application.DataTemplates.Clear();
        box.DataTemplates.AddRange(templates);

        return new ThemeVariantScope
        {
            RequestedThemeVariant = application.RequestedThemeVariant,
            Child = box,
        };
    }

    private (Control, int)? HitTest(Visual visual, Point point)
    {
        if (!visual.IsVisible)
            return null;
        // Later and higher children are drawn on top, so look at them first.
        foreach (var child in visual.GetVisualChildren().OrderBy(c => c.ZIndex).Reverse())
        {
            if (HitTest(child, point) is { } hit)
                return hit;
        }

        return visual is Control control
            && ElementOf(control) is { } id
            && Root.TranslatePoint(point, control) is { } local
            && new Rect(control.Bounds.Size).Contains(local)
            ? (control, id)
            : null;
    }

    /// <summary>
    /// Whether the file gives its root a background. A theme gives every window one too, which
    /// must not be copied: it would be that of the theme's variant while loading.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>True if it does; otherwise, false.</returns>
    private static bool SetsBackground(XamlDocument document) =>
        document.Elements[0].Attributes.Any(a => a.Name == "Background")
        || document.Elements.Any(e => e.ParentId == 0 && e.LocalName.EndsWith(".Background", StringComparison.Ordinal));

    /// <summary>A window can't go inside another, so its content goes in a box that stands for it.</summary>
    /// <param name="loaded">What the XAML made.</param>
    /// <param name="ownBackground">Whether the file gives its root a background.</param>
    /// <returns>The control to show.</returns>
    private static Control Host(object loaded, bool ownBackground)
    {
        if (loaded is not Window window)
            return loaded as Control ?? throw new InvalidDataException("The root element is not a control.");

        var content = window.Content;
        window.Content = null;
        var host = new Border
        {
            Child = content as Control ?? (content is null ? null : new TextBlock { Text = content.ToString() }),
            Padding = window.Padding,
            Width = double.IsNaN(window.Width) ? 480 : window.Width,
            Height = double.IsNaN(window.Height) ? 360 : window.Height,
        };
        if (ownBackground)
            host.Background = window.Background;

        var resources = window.Resources;
        window.Resources = new ResourceDictionary();
        host.Resources = resources;
        var styles = window.Styles.ToList();
        window.Styles.Clear();
        host.Styles.AddRange(styles);
        host.DataContext = window.DataContext;

        if (XamlSourceInfo.GetXamlSourceInfo(window) is { } info)
            XamlSourceInfo.SetXamlSourceInfo(host, info);
        return host;
    }

    private static bool IsEvent(XamlElement element, XamlAttribute attribute)
    {
        if (attribute.NamespaceUri.Length > 0 || attribute.IsNamespaceDeclaration)
            return false;

        var dot = attribute.Name.IndexOf('.');
        var owner = dot < 0
            ? FindType(element.NamespaceUri, element.LocalName)
            : FindType(AvaloniaNamespace, attribute.Name[..dot]);
        var name = attribute.Name[(dot + 1)..];
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static
            | BindingFlags.FlattenHierarchy;
        return owner is not null
            && (owner.GetMember(name, MemberTypes.Event, flags).Length > 0
                // An attached event, such as Button.Click on a panel.
                || (dot >= 0 && owner.GetField(name + "Event", flags) is not null));
    }

    /// <summary>The type an element names, among Avalonia's or in a namespace of the project's.</summary>
    /// <param name="namespaceUri">The element's namespace.</param>
    /// <param name="name">The element's name.</param>
    /// <returns>The type, or null.</returns>
    private static Type? FindType(string namespaceUri, string name)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies().AsEnumerable();
        Func<Type, bool> matches;
        if (namespaceUri == AvaloniaNamespace)
        {
            assemblies = assemblies.Where(a => a.GetName().Name?.StartsWith("Avalonia", StringComparison.Ordinal) == true);
            matches = t => t.Name == name;
        }
        else
        {
            // using:Some.Namespace, or clr-namespace:Some.Namespace;assembly=Some
            var colon = namespaceUri.IndexOf(':');
            if (colon < 0 || namespaceUri[..colon] is not ("using" or "clr-namespace"))
                return null;
            var space = namespaceUri[(colon + 1)..].Split(';')[0];
            matches = t => t.Namespace == space && t.Name == name;
        }

        return assemblies
            .Where(a => !a.IsDynamic)
            .SelectMany(a => a.GetExportedTypes())
            .FirstOrDefault(t => matches(t) && typeof(AvaloniaObject).IsAssignableFrom(t));
    }
}
