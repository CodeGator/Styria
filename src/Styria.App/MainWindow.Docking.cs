using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;

namespace Styria.App;

/// <summary>This class arranges the panels round the views, with the View menu.</summary>
public sealed partial class MainWindow
{
    private readonly Factory _factory = new() { HideToolsOnClose = true, HideDocumentsOnClose = true };
    private readonly DockControl _dock = new() { InitializeFactory = false, InitializeLayout = false };
    private Panels? _panels;
    private IRootDock? _root;

    /// <summary>This field holds where the arrangement of the panels is kept.</summary>
    /// <remarks>With null it is not kept.</remarks>
    private string? _layoutFile;

    /// <summary>This property gets how the panels are arranged now.</summary>
    public SavedLayout Layout => Panels.Capture(_root!);

    /// <summary>This method puts the panels back where they started.</summary>
    public void ResetLayout() => Arrange(Panels.Default);

    /// <summary>This method tells whether a panel is open.</summary>
    /// <param name="name">The name of the panel.</param>
    /// <returns>True if the panel is shown; otherwise, false.</returns>
    public bool IsPanelShown(string name)
    {
        var panel = _panels!.All.First(p => p.Id == name);
        return Under(_root!).Contains(panel)
            || (_root!.Windows ?? []).Any(w => w.Layout is { } inner && Under(inner).Contains(panel));
    }

    /// <summary>This method closes a panel.</summary>
    /// <param name="name">The name of the panel.</param>
    public void HidePanel(string name)
    {
        if (IsPanelShown(name))
            _factory.HideDockable(_panels!.All.First(p => p.Id == name));
    }

    /// <summary>This method brings back a closed panel, and to the front one behind a tab.</summary>
    /// <param name="name">The name of the panel.</param>
    public void ShowPanel(string name)
    {
        var panel = _panels!.All.First(p => p.Id == name);
        if (!IsPanelShown(name))
        {
            _factory.RestoreDockable(panel);
            // Where it was may be gone; then it goes back in a place of its own at the side.
            if (!IsPanelShown(name))
            {
                _root!.HiddenDockables?.Remove(panel);
                var layout = Panels.Capture(_root);
                var hidden = layout.Hidden.Where(h => h != name).ToArray();
                var main = new SavedDock("split", Children:
                    [layout.Main with { Proportion = 0.8 }, new SavedDock("tabs", 0.2, Panels: [name])]);
                Arrange(layout with { Main = main, Hidden = hidden });
            }
        }

        _factory.SetActiveDockable(panel);
    }

    /// <summary>This method keeps the arrangement of the panels when the window closes.</summary>
    /// <param name="e">The event data.</param>
    protected override void OnClosed(EventArgs e)
    {
        if (_layoutFile is not null)
            Panels.Write(_layoutFile, _root!);
        CloseFloating();
        base.OnClosed(e);
    }

    private Control BuildDock(Control centre, params (string Name, Control View)[] views)
    {
        var panels = views.Select(v => new ToolPanel(v.Name, v.View)).ToList();
        _panels = new Panels(_factory, panels, new CentrePanel(centre));
        _factory.ContextLocator = new Dictionary<string, Func<object?>>();
        _factory.DockableLocator = new Dictionary<string, Func<IDockable?>>();
        _factory.HostWindowLocator = new Dictionary<string, Func<IHostWindow?>>();
        _factory.DefaultHostWindowLocator = FloatingWindow;

        _dock.Factory = _factory;
        _dock.DataTemplates.Add(new FuncDataTemplate<ToolPanel>((panel, _) => Hold(panel?.View), supportsRecycling: false));
        _dock.DataTemplates.Add(new FuncDataTemplate<CentrePanel>((panel, _) => Hold(panel?.View), supportsRecycling: false));
        Arrange(_panels.Read(_layoutFile));
        return _dock;
    }

    /// <summary>This method makes a new place to show a panel's one view in.</summary>
    /// <param name="view">The view to show, or null.</param>
    /// <returns>The control to put in the panel.</returns>
    /// <remarks>A view can only be in one place, so it is taken from wherever it was last.</remarks>
    private static Control Hold(Control? view)
    {
        var holder = new Decorator();
        if (view is null)
            return holder;
        holder.AttachedToVisualTree += (_, _) => Take();
        Take();
        return holder;

        void Take()
        {
            if (view.Parent == holder)
                return;
            if (view.Parent is Decorator old)
                old.Child = null;
            holder.Child = view;
        }
    }

    private IHostWindow FloatingWindow()
    {
        var window = new HostWindow();
        // Keys pressed in a panel that floats do what they do in the main window.
        foreach (var binding in KeyBindings)
            window.KeyBindings.Add(binding);
        window.KeyDown += (_, e) => OnKeyDown(e);
        return window;
    }

    private void Arrange(SavedLayout layout)
    {
        CloseFloating();
        _root = _panels!.Build(layout);
        _dock.Layout = _root;
    }

    private void CloseFloating()
    {
        foreach (var window in _root?.Windows?.ToList() ?? [])
            _factory.CloseWindow(window);
    }

    private static IEnumerable<IDockable> Under(IDock dock) =>
        (dock.VisibleDockables ?? []).SelectMany(d => d is IDock inner ? Under(inner).Prepend(d) : [d]);

    private Avalonia.Controls.MenuItem ViewMenu()
    {
        var items = _panels!.All.Select(panel =>
        {
            var item = new Avalonia.Controls.MenuItem { Header = panel.Id, ToggleType = MenuItemToggleType.CheckBox };
            item.Click += (_, _) =>
            {
                if (IsPanelShown(panel.Id))
                    HidePanel(panel.Id);
                else
                    ShowPanel(panel.Id);
            };
            return item;
        }).ToList();
        var reset = new Avalonia.Controls.MenuItem { Header = "_Reset layout" };
        reset.Click += (_, _) => ResetLayout();
        var hidden = new Avalonia.Controls.MenuItem { Header = "Show _hidden controls" };
        hidden.Click += (_, _) => ShowHiddenTools();
        var view = Top("_View", [.. items, new Separator(), hidden, reset]);
        view.SubmenuOpened += (_, _) =>
        {
            foreach (var item in items)
                item.IsChecked = IsPanelShown((string)item.Header!);
            hidden.IsEnabled = HiddenTools.Count > 0;
        };
        return view;
    }

    /// <summary>This method finds where the pointer is over a control.</summary>
    /// <param name="e">The pointer's event data.</param>
    /// <param name="target">The control the position is relative to.</param>
    /// <returns>The position of the pointer.</returns>
    /// <remarks>The control may be in another window, because a panel can float.</remarks>
    private static Point At(PointerEventArgs e, Visual target)
    {
        if (e.Source is Visual source && TopLevel.GetTopLevel(source) is { } from
            && TopLevel.GetTopLevel(target) is { } to && from != to)
            return target.PointToClient(from.PointToScreen(e.GetPosition(from)));
        return e.GetPosition(target);
    }
}
