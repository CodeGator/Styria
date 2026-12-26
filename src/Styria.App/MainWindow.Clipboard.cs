using Styria.Model;
using Styria.Preview;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace Styria.App;

/// <summary>This class copies, cuts, pastes, and duplicates controls.</summary>
/// <remarks>It also nudges them with the arrow keys.</remarks>
public sealed partial class MainWindow
{
    /// <summary>This field holds what was last copied, and the prefixes its file declared.</summary>
    /// <remarks>The prefixes are needed to paste into another file.</remarks>
    private (string Text, (string Name, string Value)[] Prefixes)? _copied;

    private readonly List<(MenuItem Item, Func<bool> Can)> _clipboardItems = [];

    private bool CanChange => !Trying && _draft is null && _document is not null;

    private bool CanTake => CanChange && Tops().Count > 0;

    /// <summary>This method copies the selected controls to the clipboard.</summary>
    /// <returns>True if anything was copied; otherwise, false.</returns>
    public async Task<bool> CopySelected()
    {
        if (!CanTake || Clipboard is not { } clipboard)
            return false;
        var tops = Tops();
        var text = Copied(tops);
        var prefixes = new List<(string, string)>();
        foreach (var id in tops)
        {
            for (int? at = id; at is { } step; at = _document!.Elements[step].ParentId)
            {
                prefixes.AddRange(_document!.Elements[step].Attributes
                    .Where(a => a.Name.StartsWith("xmlns:", StringComparison.Ordinal))
                    .Select(a => (a.Name, a.Value)));
            }
        }

        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "Could not copy to the clipboard");
            _status.Text = $"Could not copy: {e.Message}";
            return false;
        }

        _copied = (text, [.. prefixes.Distinct()]);
        _status.Text = tops.Count == 1 ? $"Copied {_document!.Elements[tops[0]].Name}." : $"Copied {tops.Count} controls.";
        return true;
    }

    /// <summary>This method copies the selected controls to the clipboard, then deletes them.</summary>
    public async Task CutSelected()
    {
        // Only what is safely on the clipboard is taken out.
        var (document, chosen) = (_document, Selection);
        if (await CopySelected() && document == _document && chosen.SequenceEqual(Selection))
            DeleteSelected();
    }

    /// <summary>This method adds the controls on the clipboard to the design.</summary>
    public async Task Paste()
    {
        if (!CanChange || Clipboard is not { } clipboard)
            return;
        string? text;
        try
        {
            text = (await clipboard.TryGetTextAsync())?.Trim();
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "Could not paste from the clipboard");
            _status.Text = $"Could not paste: {e.Message}";
            return;
        }

        if (text is not ['<', not ('?' or '!' or '/'), ..])
        {
            _status.Text = "There is no XAML on the clipboard.";
            return;
        }

        // What was just copied and is still selected goes beside itself, not inside.
        var itself = CanTake && Copied(Tops()) == text;
        Put("Pasted", text, itself);
    }

    /// <summary>This method adds a copy of each selected control beside it.</summary>
    public void DuplicateSelected()
    {
        if (CanTake)
            Put("Duplicated", Copied(Tops()), beside: true);
    }

    /// <summary>This method moves the selected control a step, where it is free to move.</summary>
    /// <param name="by">How far to move.</param>
    public void Nudge(Vector by)
    {
        if (!CanTake || _preview is not { } preview)
            return;
        UpdateLayout();
        var moving = Tops().Where(id => preview.IsFreelyPlaced(_document!, id)).ToList();
        if (moving.Count == 0)
        {
            _status.Text = "Its panel decides where it goes. Drag it to change the order.";
            return;
        }

        EditSelected("Moved", copy =>
        {
            foreach (var id in moving)
                preview.Move(copy, id, by);
        });
    }

    /// <summary>This method makes the clipboard menu entries.</summary>
    /// <returns>The menu entries.</returns>
    /// <remarks>It is called afresh for each menu they go in.</remarks>
    private object[] ClipboardItems()
    {
        MenuItem Entry(string header, Key key, Func<bool> can, Action run)
        {
            var item = new MenuItem { Header = header, InputGesture = new KeyGesture(key, KeyModifiers.Control) };
            item.Click += (_, _) => run();
            _clipboardItems.Add((item, can));
            item.IsEnabled = can();
            return item;
        }

        return
        [
            Entry("Cu_t", Key.X, () => CanTake, async () => await CutSelected()),
            Entry("_Copy", Key.C, () => CanTake, async () => await CopySelected()),
            Entry("_Paste", Key.V, () => CanChange, async () => await Paste()),
            Entry("D_uplicate", Key.D, () => CanTake, DuplicateSelected),
        ];
    }

    private ContextMenu DesignMenu()
    {
        var delete = new MenuItem { Header = "_Delete", InputGesture = new KeyGesture(Key.Delete) };
        delete.Click += (_, _) => DeleteSelected();
        _clipboardItems.Add((delete, () => CanTake));
        var menu = new ContextMenu { ItemsSource = ClipboardItems().Append(delete).Append(new Separator()).Concat(FormatItems()).ToList() };
        menu.Opening += (_, _) => UpdateClipboardItems();
        return menu;
    }

    private void UpdateClipboardItems()
    {
        foreach (var (item, can) in _clipboardItems)
            item.IsEnabled = can();
    }

    private string Copied(IEnumerable<int> ids) => string.Join("\n", ids.Select(_document!.Fragment));

    private void Put(string done, string text, bool beside)
    {
        if (_document is null)
            return;
        var place = beside && CanTake
            ? XamlPreview.PlaceBeside(_document, Tops()[^1])
            : XamlPreview.PlaceFor(_document, _selected);
        if (place is not { } at)
        {
            _status.Text = "There is nowhere to put it: this file has no panel or empty box.";
            return;
        }

        var pasted = new List<int>();
        Edit(done, copy =>
        {
            if (_copied is { } copied && copied.Text == text)
            {
                foreach (var (name, value) in copied.Prefixes)
                {
                    if (text.Contains(name[6..] + ":", StringComparison.Ordinal)
                        && copy.Elements[0].Attributes.All(a => a.Name != name))
                        copy.SetAttribute(0, name, value);
                }
            }

            var after = at.AfterId;
            foreach (var fragment in XamlDocument.Split(text))
                pasted.Add((after = copy.Paste(at.ParentId, fragment, after)).Value);
            return pasted[0];
        });

        // Each went after the one before, so their ids still hold.
        if (pasted.Count > 1 && _selected == pasted[0])
            Choose(pasted[0], pasted.Skip(1), syncTree: true);
    }

    private bool ClipboardKey(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.C: _ = CopySelected(); return true;
                case Key.X: _ = CutSelected(); return true;
                case Key.V: _ = Paste(); return true;
                case Key.D: DuplicateSelected(); return true;
            }
        }

        // The arrows are the design's only while it has the keyboard.
        if (e.Source != _overlay || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
            return false;
        var step = e.KeyModifiers == KeyModifiers.Shift ? 10 : 1;
        Vector? by = e.Key switch
        {
            Key.Left => new Vector(-step, 0),
            Key.Right => new Vector(step, 0),
            Key.Up => new Vector(0, -step),
            Key.Down => new Vector(0, step),
            _ => null,
        };
        if (by is { } move)
            Nudge(move);
        return by is not null;
    }
}
