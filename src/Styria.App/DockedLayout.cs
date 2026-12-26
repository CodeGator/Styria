using System.Text.Json;
using Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;

namespace Styria.App;

/// <summary>This class is a panel that can be moved about, closed, and brought back.</summary>
public sealed class ToolPanel : Tool
{
    /// <summary>This property gets what the panel shows.</summary>
    public Control View { get; }

    /// <summary>This constructor creates a panel.</summary>
    /// <param name="name">The panel's name, which is also its title.</param>
    /// <param name="view">What the panel shows.</param>
    public ToolPanel(string name, Control view)
    {
        Id = Title = name;
        View = view;
        CanPin = false;
    }
}

/// <summary>This class is the panel in the middle that holds the open views.</summary>
/// <remarks>It cannot be closed, moved or floated.</remarks>
public sealed class CentrePanel : Tool
{
    /// <summary>This property gets what the panel shows.</summary>
    public Control View { get; }

    /// <summary>This constructor creates the middle panel.</summary>
    /// <param name="view">What it shows.</param>
    public CentrePanel(Control view)
    {
        Id = Title = "Views";
        View = view;
        CanClose = CanPin = CanFloat = CanDrag = CanDrop = false;
    }
}

/// <summary>This record describes part of an arrangement of panels, as it is kept.</summary>
/// <param name="Kind">What the part is: a row, column, stack of tabs or panel.</param>
/// <param name="Proportion">The share of the space it takes.</param>
/// <param name="Vertical">Whether it is laid out top to bottom.</param>
/// <param name="Panels">The panels in a stack of tabs.</param>
/// <param name="Active">The panel at the front of a stack of tabs.</param>
/// <param name="Children">The parts inside a row or column.</param>
/// <remarks>It is a row or column, a stack of tabs, or the middle.</remarks>
public sealed record SavedDock(
    string Kind, double Proportion = 0, bool Vertical = false,
    string[]? Panels = null, string? Active = null, SavedDock[]? Children = null);

/// <summary>This record describes a window of panels taken out of the main one, as it is kept.</summary>
/// <param name="X">The window's left edge.</param>
/// <param name="Y">The window's top edge.</param>
/// <param name="Width">The window's width.</param>
/// <param name="Height">The window's height.</param>
/// <param name="Content">The panels in it.</param>
public sealed record SavedWindow(double X, double Y, double Width, double Height, SavedDock Content);

/// <summary>This record describes the arrangement of the panels, as it is kept.</summary>
/// <param name="Main">The arrangement in the main window.</param>
/// <param name="Hidden">The names of the panels that are closed.</param>
/// <param name="Windows">The windows taken out of the main one.</param>
public sealed record SavedLayout(SavedDock Main, string[] Hidden, SavedWindow[] Windows);

/// <summary>This class builds, captures, and keeps the arrangement of the panels.</summary>
public sealed class Panels(Factory factory, IReadOnlyList<ToolPanel> panels, CentrePanel centre)
{
    private const int MaxSavedBytes = 64 * 1024;

    /// <summary>This property lists every panel.</summary>
    public IReadOnlyList<ToolPanel> All => panels;

    /// <summary>This property is the arrangement the panels start in.</summary>
    public static SavedLayout Default { get; } = new(
        new SavedDock("split", Vertical: true, Children:
        [
            new SavedDock("split", 0.8, Children:
            [
                new SavedDock("tabs", 0.12, Panels: ["Toolbox"]),
                new SavedDock("split", 0.18, Vertical: true, Children:
                [
                    new SavedDock("tabs", 0.35, Panels: ["Project"]),
                    new SavedDock("tabs", 0.65, Panels: ["Tree"]),
                ]),
                new SavedDock("centre", 0.42),
                new SavedDock("tabs", 0.28, Panels: ["Properties", "Events"], Active: "Properties"),
            ]),
            new SavedDock("tabs", 0.2, Panels: ["Problems"]),
        ]), [], []);

    /// <summary>This method makes the arrangement of panels from a kept one.</summary>
    /// <param name="saved">The arrangement to make.</param>
    /// <returns>The root of the panels.</returns>
    public IRootDock Build(SavedLayout saved)
    {
        var main = Make(saved.Main);
        var root = factory.CreateRootDock();
        root.IsCollapsable = false;
        root.VisibleDockables = factory.CreateList<IDockable>(main);
        root.ActiveDockable = root.DefaultDockable = main;
        root.HiddenDockables = factory.CreateList<IDockable>();
        root.Windows = factory.CreateList<IDockWindow>();
        factory.InitLayout(root);

        foreach (var window in saved.Windows)
        {
            var inner = factory.CreateRootDock();
            var content = Make(window.Content);
            inner.VisibleDockables = factory.CreateList<IDockable>(content);
            inner.ActiveDockable = inner.DefaultDockable = content;
            var floating = factory.CreateDockWindow();
            (floating.X, floating.Y, floating.Width, floating.Height) = (window.X, window.Y, window.Width, window.Height);
            floating.Layout = inner;
            factory.AddWindow(root, floating);
            floating.Present(false);
        }

        foreach (var panel in panels.Where(p => saved.Hidden.Contains(p.Id)))
        {
            panel.Factory = factory;
            panel.Owner = root;
            root.HiddenDockables.Add(panel);
        }

        return root;
    }

    /// <summary>This method takes the arrangement the panels are in now.</summary>
    /// <param name="root">The root of the panels.</param>
    /// <returns>The arrangement.</returns>
    public static SavedLayout Capture(IRootDock root)
    {
        var main = Describe(root.VisibleDockables![0]) ?? Default.Main;
        var windows = (root.Windows ?? [])
            .Select(w => w.Layout?.VisibleDockables is [var content, ..] && Describe(content) is { } inside
                ? new SavedWindow(Finite(w.X), Finite(w.Y), Finite(w.Width), Finite(w.Height), inside)
                : null)
            .OfType<SavedWindow>().ToArray();
        var hidden = (root.HiddenDockables ?? []).OfType<ToolPanel>().Select(p => p.Id).ToArray();
        return new SavedLayout(main, hidden, windows);
    }

    /// <summary>This method tells whether a kept arrangement is usable.</summary>
    /// <param name="saved">The arrangement to check.</param>
    /// <returns>True if the arrangement makes sense; otherwise, false.</returns>
    /// <remarks>It must have the middle once, and no panel twice.</remarks>
    public bool Fits(SavedLayout saved)
    {
        var names = new List<string>();
        var middles = 0;
        bool Walk(SavedDock? dock, int depth, bool floating)
        {
            if (dock is null || depth > 12)
                return false;
            switch (dock.Kind)
            {
                case "centre":
                    middles++;
                    return !floating;
                case "tabs":
                    names.AddRange(dock.Panels ?? []);
                    return dock.Panels is { Length: > 0 };
                case "split":
                    return dock.Children is { Length: > 0 } && dock.Children.All(c => Walk(c, depth + 1, floating));
                default:
                    return false;
            }
        }

        if (saved.Main is null || saved.Hidden is null || saved.Windows is null || !Walk(saved.Main, 0, false)
            || !saved.Windows.All(w => w is not null && Walk(w.Content, 0, true)))
            return false;
        names.AddRange(saved.Hidden);
        return middles == 1 && names.Count == names.Distinct().Count() && names.ToHashSet().SetEquals(panels.Select(p => p.Id));
    }

    /// <summary>This method reads the arrangement kept in a file.</summary>
    /// <param name="path">The path of the file, or null if there is none.</param>
    /// <returns>The arrangement kept in a file, or the usual one if there is none that fits.</returns>
    public SavedLayout Read(string? path)
    {
        try
        {
            if (path is not null && File.Exists(path) && new FileInfo(path).Length <= MaxSavedBytes
                && JsonSerializer.Deserialize<SavedLayout>(File.ReadAllText(path)) is { } saved)
            {
                // One kept before there was a Project panel gets it beside the tree.
                saved = WithProject(saved);
                if (Fits(saved))
                    return saved;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return Default;
    }

    /// <summary>This method keeps an arrangement of the panels in a file.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="root">The root of the panels.</param>
    public static void Write(string path, IRootDock root)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(Capture(root)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Losing the arrangement is not worth stopping anyone for.
        }
    }

    private IDockable Make(SavedDock saved)
    {
        var proportion = saved.Proportion > 0 ? saved.Proportion : double.NaN;
        if (saved.Kind == "centre")
        {
            centre.Proportion = proportion;
            return centre;
        }

        if (saved.Kind == "tabs")
        {
            var mine = saved.Panels!.Select(Named).ToList();
            var tabs = factory.CreateToolDock();
            tabs.Proportion = proportion;
            tabs.VisibleDockables = factory.CreateList<IDockable>([.. mine]);
            tabs.ActiveDockable = mine.FirstOrDefault(p => p.Id == saved.Active) ?? mine[0];
            return tabs;
        }

        var split = factory.CreateProportionalDock();
        split.Proportion = proportion;
        split.Orientation = saved.Vertical ? Orientation.Vertical : Orientation.Horizontal;
        var children = new List<IDockable>();
        foreach (var child in saved.Children!)
        {
            if (children.Count > 0)
                children.Add(factory.CreateProportionalDockSplitter());
            children.Add(Make(child));
        }

        split.VisibleDockables = factory.CreateList<IDockable>([.. children]);
        return split;
    }

    private ToolPanel Named(string name) => panels.First(p => p.Id == name);

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    private static SavedDock? Describe(IDockable dockable)
    {
        var proportion = Finite(dockable.Proportion);
        if (dockable is CentrePanel)
            return new SavedDock("centre", proportion);
        if (dockable is not IDock dock)
            return null;
        if (dock is IToolDock)
        {
            var names = dock.VisibleDockables?.OfType<ToolPanel>().Select(p => p.Id).ToArray() ?? [];
            return names.Length == 0 ? null
                : new SavedDock("tabs", proportion, Panels: names, Active: dock.ActiveDockable?.Id);
        }

        var children = (dock.VisibleDockables ?? []).Select(Describe).OfType<SavedDock>().ToArray();
        return children.Length == 0 ? null
            : new SavedDock("split", proportion, dock is IProportionalDock { Orientation: Orientation.Vertical },
                Children: children);
    }

    private static SavedLayout WithProject(SavedLayout saved)
    {
        const string name = "Project";
        var found = false;
        SavedDock? Add(SavedDock? dock, int depth)
        {
            if (dock is null || depth > 12)
                return dock;
            if (dock.Panels?.Contains("Tree") == true && !found)
            {
                found = true;
                return dock with { Panels = [name, .. dock.Panels], Active = name };
            }

            return dock.Children is null ? dock : dock with { Children = dock.Children.Select(c => Add(c, depth + 1)!).ToArray() };
        }

        if (saved.Main is null || saved.Hidden is null || saved.Windows is null || Has(saved.Main, 0)
            || saved.Hidden.Contains(name) || saved.Windows.Any(w => w is not null && Has(w.Content, 0)))
            return saved;
        var main = Add(saved.Main, 0)!;
        // With the tree closed or floating, it waits in the View menu.
        return found ? saved with { Main = main } : saved with { Hidden = [.. saved.Hidden, name] };

        static bool Has(SavedDock? dock, int depth) => dock is not null && depth <= 12
            && (dock.Panels?.Contains(name) == true || dock.Children?.Any(c => Has(c, depth + 1)) == true);
    }
}
