using Styria.Code;
using Styria.Preview;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.CodeAnalysis.CSharp;

namespace Styria.App;

/// <summary>This class deals with handlers that the XAML names and the code no longer has.</summary>
public sealed partial class MainWindow
{
    private readonly Border _lost = new()
    {
        IsVisible = false,
        Background = new SolidColorBrush(Colors.OrangeRed, 0.18),
        Padding = new Thickness(8),
    };

    /// <summary>This field holds what each method looked like when last seen.</summary>
    /// <remarks>It is used to recognise a method under a new name.</remarks>
    private readonly Dictionary<string, Method> _known = [];
    private readonly HashSet<string> _ignored = [];
    private ClassCode? _class;

    /// <summary>This method points every event that names one method at another, as a single edit.</summary>
    /// <param name="from">The name of the method now named.</param>
    /// <param name="to">The name to point at.</param>
    public void Relink(string from, string to)
    {
        if (_document is null || !Wired().TryGetValue(from, out var wires))
            return;
        Edit($"Replaced {from} with {to}", copy =>
        {
            foreach (var wire in wires)
                copy.SetAttribute(wire.Id, wire.Event.Name, to);
            return _selected;
        });
    }

    /// <summary>This method takes a method's name off every event that has it.</summary>
    /// <param name="method">The name of the method.</param>
    public void Unlink(string method)
    {
        if (_document is null || !Wired().TryGetValue(method, out var wires))
            return;
        Edit($"Removed {method}", copy =>
        {
            foreach (var wire in wires)
                copy.RemoveAttribute(wire.Id, wire.Event.Name);
            return _selected;
        });
    }

    /// <summary>This method writes a missing method into the code, to be saved with the rest.</summary>
    /// <param name="method">The name of the method.</param>
    public void CreateMissing(string method)
    {
        if (_document is null || !Wired().TryGetValue(method, out var wires))
            return;
        var info = wires[0].Event;
        if (!wires.All(w => w.Event.ArgsTypes.Contains(info.ArgsType)))
        {
            _status.Text = $"{method} is named by events that need different arguments.";
            return;
        }

        try
        {
            var code = ReadCode();
            code.Add(new Handler(method, info.ArgsNamespace, info.ArgsType));
            SetCode(code.Text);
            ScanCode();
            _status.Text = $"Added {method} to the code. Not saved.";
            ShowMissing();
            ShowTitle();
            ShowProperties();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = e.Message;
        }
    }

    /// <summary>This method groups the events that name a method, by that name.</summary>
    /// <returns>The events, by the name of the method.</returns>
    private Dictionary<string, List<Wire>> Wired()
    {
        var wired = new Dictionary<string, List<Wire>>();
        foreach (var element in _document!.Elements)
        {
            var named = element.Attributes.Where(a => SyntaxFacts.IsValidIdentifier(a.Value)).ToList();
            if (named.Count == 0)
                continue;
            var events = XamlPreview.EventsOf(_document, element.Id).ToDictionary(e => e.Name);
            foreach (var attribute in named)
            {
                if (!events.TryGetValue(attribute.Name, out var info))
                    continue;
                if (!wired.TryGetValue(attribute.Value, out var wires))
                    wired[attribute.Value] = wires = [];
                wires.Add(new Wire(element.Id, info));
            }
        }

        return wired;
    }

    /// <summary>This method shows the first handler that is named but missing, with what can be done.</summary>
    private void ShowMissing()
    {
        _lost.IsVisible = false;
        // With no readable code there is no telling what is missing.
        if (_document is null || _class is null)
            return;

        var wired = Wired();
        var missing = wired.Keys.Where(n => !_class.Members.Contains(n)).ToList();
        var renamed = Renames(wired, missing);

        // Remember what is there now, and keep what has gone for as long as it is still named.
        foreach (var gone in _known.Keys.Where(n => !missing.Contains(n)).ToList())
            _known.Remove(gone);
        foreach (var method in _class.Methods)
            _known[method.Name] = method;

        var shown = missing.Where(n => !_ignored.Contains(n)).ToList();
        if (shown.Count == 0)
            return;

        var name = shown[0];
        var wires = wired[name];
        var events = string.Join(", ", wires.Select(w => $"{_document.Elements[w.Id].LocalName}.{w.Event.Name}").Distinct());
        var suggestion = renamed.GetValueOrDefault(name);
        var others = shown.Count > 1 ? $" ({shown.Count - 1} more after this)" : "";
        var question = suggestion is null
            ? $"The XAML names {name} for {events}, but the code has no such method.{others}"
            : $"{name} looks like it's now {suggestion}. Update the XAML?{others}";

        var actions = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 8, LineSpacing = 8 };
        if (suggestion is not null)
            actions.Children.Add(Action($"Use {suggestion}", () => Relink(name, suggestion)));

        var compatible = _class.Methods.Where(m => m.Name != suggestion && m.ArgsType is { } type
            && wires.All(w => w.Event.ArgsTypes.Contains(type))).Select(m => m.Name).Distinct().ToList();
        if (compatible.Count > 0)
        {
            var pick = new ComboBox { ItemsSource = compatible, PlaceholderText = "Use another method" };
            pick.SelectionChanged += (_, _) =>
            {
                if (pick.SelectedItem is string chosen)
                    Relink(name, chosen);
            };
            actions.Children.Add(pick);
        }

        actions.Children.Add(Action($"Create {name}", () => CreateMissing(name)));
        actions.Children.Add(Action("Remove from XAML", () => Unlink(name)));
        actions.Children.Add(Action("Ignore", () =>
        {
            _ignored.Add(name);
            ShowMissing();
        }));

        _lost.Child = new StackPanel
        {
            Spacing = 8,
            Children = { new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap }, actions },
        };
        _lost.IsVisible = true;
    }

    /// <summary>This method works out which missing methods were renamed.</summary>
    /// <param name="wired">The events that name a method, by that name.</param>
    /// <param name="missing">The names of methods that are gone.</param>
    /// <returns>The new name for each method that was renamed.</returns>
    /// <remarks>
    /// A method was renamed if exactly one new one is otherwise the same, and that one matches nothing
    /// else that is gone.
    /// </remarks>
    private Dictionary<string, string> Renames(Dictionary<string, List<Wire>> wired, List<string> missing)
    {
        var added = _class!.Methods.Where(m => !_known.ContainsKey(m.Name) && !wired.ContainsKey(m.Name)).ToList();
        var matches = missing
            .Where(_known.ContainsKey)
            .Select(name => (name, found: added.Where(m => m.Shape == _known[name].Shape).ToList()))
            .Where(match => match.found.Count == 1)
            .Select(match => (match.name, to: match.found[0].Name))
            .ToList();
        return matches.GroupBy(m => m.to).Where(g => g.Count() == 1)
            .ToDictionary(g => g.First().name, g => g.Key);
    }

    private static Button Action(string text, Action run)
    {
        var button = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => run();
        return button;
    }

    /// <summary>This record is one event in the XAML that names a method.</summary>
    /// <param name="Id">The id of the element.</param>
    /// <param name="Event">The event that names the method.</param>
    private sealed record Wire(int Id, EventInfoItem Event);
}
