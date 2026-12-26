using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This enum is the side or middle that controls are lined up by.</summary>
public enum Alignment
{
    /// <summary>This value lines controls up along their left edges.</summary>
    Left,

    /// <summary>This value lines controls up along their horizontal centers.</summary>
    Center,

    /// <summary>This value lines controls up along their right edges.</summary>
    Right,

    /// <summary>This value lines controls up along their top edges.</summary>
    Top,

    /// <summary>This value lines controls up along their vertical middles.</summary>
    Middle,

    /// <summary>This value lines controls up along their bottom edges.</summary>
    Bottom,
}

/// <summary>This class handles several controls selected at once.</summary>
/// <remarks>
/// One of them leads: it has the handles, the properties shown are its own, and the others are lined up
/// and sized by it.
/// </remarks>
public sealed partial class MainWindow
{
    private readonly List<int> _others = [];
    private readonly List<Border> _otherOutlines = [];

    /// <summary>This field holds the control under the pointer when one of several was pressed.</summary>
    private int? _clicked;

    /// <summary>This property lists every selected element, the leading one first.</summary>
    public IReadOnlyList<int> Selection => _selected is { } id ? [id, .. _others] : [];

    /// <summary>This method adds a control to the selection as its leader, or takes it out.</summary>
    /// <param name="id">The id of the control.</param>
    public void Toggle(int id)
    {
        if (_document is null)
            return;
        // The window holds everything else, so it isn't one of several.
        if (_selected is not { } leading || _document.Elements[leading].ParentId is null
            || _document.Elements[id].ParentId is null)
        {
            Select(id);
            return;
        }

        var all = Selection.ToList();
        if (!all.Remove(id))
            all.Insert(0, id);
        Choose(all.Count > 0 ? all[0] : null, all.Skip(1), syncTree: true);
    }

    /// <summary>This method lines the other selected controls up with the leading one.</summary>
    /// <param name="how">How to line them up.</param>
    /// <remarks>It moves only controls that are free to move.</remarks>
    public void Align(Alignment how)
    {
        if (!CanChange || _preview is not { } preview || _selected is not { } leading)
            return;
        UpdateLayout();
        if (BoxOf(leading) is not { } to)
            return;
        var moves = new List<(int Id, Vector By)>();
        var held = 0;
        foreach (var id in Tops().Where(i => i != leading))
        {
            if (!preview.IsFreelyPlaced(_document!, id) || BoxOf(id) is not { } box)
            {
                held++;
                continue;
            }

            moves.Add((id, how switch
            {
                Alignment.Left => new Vector(to.Left - box.Left, 0),
                Alignment.Center => new Vector(to.Center.X - box.Center.X, 0),
                Alignment.Right => new Vector(to.Right - box.Right, 0),
                Alignment.Top => new Vector(0, to.Top - box.Top),
                Alignment.Middle => new Vector(0, to.Center.Y - box.Center.Y),
                _ => new Vector(0, to.Bottom - box.Bottom),
            }));
        }

        EditSelected("Aligned", copy =>
        {
            foreach (var (id, by) in moves)
                preview.Move(copy, id, by);
        });
        if (held > 0)
            _status.Text = $"{held} couldn't be moved: their panel decides where they go.";
    }

    /// <summary>This method gives the other selected controls the leading one's width, height, or both.</summary>
    /// <param name="width">Whether to match the width.</param>
    /// <param name="height">Whether to match the height.</param>
    public void MatchSize(bool width, bool height)
    {
        if (!CanChange || _preview is not { } preview || _selected is not { } leading)
            return;
        UpdateLayout();
        if (BoxOf(leading) is not { } to)
            return;
        var changes = Tops().Where(i => i != leading).Select(i => (Id: i, Box: BoxOf(i))).Where(c => c.Box is not null)
            .Select(c => (c.Id, Edges: new Thickness(0, 0,
                width ? to.Width - c.Box!.Value.Width : 0, height ? to.Height - c.Box!.Value.Height : 0)))
            .ToList();
        EditSelected("Sized", copy =>
        {
            foreach (var (id, edges) in changes)
                preview.Resize(copy, id, edges);
        });
    }

    private bool IsSelected(int id) => _selected == id || _others.Contains(id);

    /// <summary>This method lists the selected controls to act on, in the file's order.</summary>
    /// <returns>The ids of the controls.</returns>
    /// <remarks>It leaves out the root, and any control that is inside another selected one.</remarks>
    private List<int> Tops()
    {
        var chosen = Selection.ToHashSet();
        return Selection.Where(Outermost).Order().ToList();

        bool Outermost(int id)
        {
            if (_document!.Elements[id].ParentId is null)
                return false;
            for (var up = _document.Elements[id].ParentId; up is { } step; up = _document.Elements[step].ParentId)
            {
                if (chosen.Contains(step))
                    return false;
            }

            return true;
        }
    }

    private void Lead(int id)
    {
        if (id != _selected)
            Choose(id, Selection.Where(other => other != id).ToList(), syncTree: true);
    }

    private void TreeSelectionChanged()
    {
        if (_syncing || _document is null)
            return;
        var ids = _tree.SelectedItems.OfType<TreeViewItem>().Select(i => (int)i.Tag!).ToList();
        if (ids.Count == 0)
            return;
        var leading = _selected is { } id && ids.Contains(id) ? id : ids[^1];
        var others = _document.Elements[leading].ParentId is null
            ? []
            : ids.Where(i => i != leading && _document.Elements[i].ParentId is not null).ToList();
        Choose(leading, others, syncTree: false);
    }

    /// <summary>This method changes several elements in place, so the same ones stay selected.</summary>
    /// <param name="done">What the edit is called, for undo.</param>
    /// <param name="edit">Makes the change.</param>
    private void EditSelected(string done, Action<Model.XamlDocument> edit)
    {
        var (leading, others) = (_selected, _others.ToList());
        Edit(done, copy =>
        {
            edit(copy);
            return leading;
        });
        Choose(leading, others, syncTree: true);
    }

    /// <summary>This method gives a property to every selected control that has it.</summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="value">The value to give, or null to take it off.</param>
    /// <remarks>A name goes only to the leader.</remarks>
    private void SetOnSelection(string name, string? value)
    {
        if (_selected is not { } id || _preview is null || _document is null)
            return;
        if (_others.Count == 0 || name is "Name" or "x:Name")
        {
            if (value is null)
                Reset(id, name);
            else
                Change(id, name, value);
            return;
        }

        var having = Selection
            .Where(i => i == id || _preview.PropertiesOf(_document, i).Any(p => p.Name == name)).ToList();
        EditSelected($"{(value is null ? "Reset" : "Changed")} {name} on {having.Count} controls", copy =>
        {
            foreach (var each in having)
            {
                if (value is null)
                    copy.RemoveAttribute(each, name);
                else
                    copy.SetAttribute(each, name, value);
            }
        });
    }

    private object[] FormatItems()
    {
        MenuItem Entry(string header, Action run)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => run();
            return item;
        }

        MenuItem Group(string header, params object[] items)
        {
            var group = new MenuItem { Header = header, ItemsSource = items };
            _clipboardItems.Add((group, () => CanChange && _others.Count > 0));
            group.IsEnabled = CanChange && _others.Count > 0;
            return group;
        }

        return
        [
            Group("_Align", Entry("_Lefts", () => Align(Alignment.Left)), Entry("_Centers", () => Align(Alignment.Center)),
                Entry("_Rights", () => Align(Alignment.Right)), new Separator(),
                Entry("_Tops", () => Align(Alignment.Top)), Entry("_Middles", () => Align(Alignment.Middle)),
                Entry("_Bottoms", () => Align(Alignment.Bottom))),
            Group("_Make same size", Entry("_Width", () => MatchSize(true, false)),
                Entry("_Height", () => MatchSize(false, true)), Entry("_Both", () => MatchSize(true, true))),
        ];
    }

    /// <summary>This method outlines the selected controls other than the leading one.</summary>
    /// <param name="by">How far the leading control has moved.</param>
    private void PlaceOthers(Vector by)
    {
        while (_otherOutlines.Count < _others.Count)
        {
            var outline = new Border
            {
                BorderBrush = Brushes.DodgerBlue,
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Colors.DodgerBlue, 0.3),
                IsHitTestVisible = false,
            };
            _otherOutlines.Add(outline);
            _overlay.Children.Add(outline);
        }

        for (var i = 0; i < _otherOutlines.Count; i++)
        {
            if (i < _others.Count && _document is not null && BoxOf(_others[i]) is { } box)
                Place(_otherOutlines[i], box.Translate(by));
            else
                _otherOutlines[i].IsVisible = false;
        }
    }
}
