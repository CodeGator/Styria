using System.Reflection;
using Styria.Model;

namespace Styria.Preview;

/// <summary>This record is an event a control can raise.</summary>
/// <param name="Name">The attribute that names its handler.</param>
/// <param name="ArgsNamespace">The namespace of its argument type.</param>
/// <param name="ArgsType">The argument type's name.</param>
/// <param name="ArgsTypes">That name and the names of the types it is derived from.</param>
/// <param name="Description">What it tells of, where its library says.</param>
public sealed record EventInfoItem(
    string Name, string ArgsNamespace, string ArgsType, IReadOnlyList<string> ArgsTypes, string? Description);

// The events of a control that a handler can be written for.
public sealed partial class XamlPreview
{
    /// <summary>This method lists the events of an element's type that a code-behind method can handle.</summary>
    /// <param name="document">The document.</param>
    /// <param name="elementId">The id of the element.</param>
    /// <returns>The events.</returns>
    public static IReadOnlyList<EventInfoItem> EventsOf(XamlDocument document, int elementId)
    {
        var element = document.Elements[elementId];
        return FindType(element.NamespaceUri, element.LocalName) is { } type ? EventsOf(type) : [];
    }

    /// <summary>This method picks the event a double-click on a control makes a handler for.</summary>
    /// <param name="document">The document.</param>
    /// <param name="elementId">The id of the element.</param>
    /// <returns>The name of the event, or null if there is none.</returns>
    /// <remarks>
    /// It is what the control's kind is mostly used for, else one of its own, else being loaded.
    /// </remarks>
    public static string? DefaultEvent(XamlDocument document, int elementId)
    {
        var element = document.Elements[elementId];
        if (FindType(element.NamespaceUri, element.LocalName) is not { } type)
            return null;
        var events = EventsOf(type).Select(e => e.Name).ToList();
        string[] usual = ["IsCheckedChanged", "Click", "TextChanged", "SelectionChanged", "SelectedDateChanged",
            "SelectedTimeChanged", "ColorChanged", "ValueChanged"];
        var own = type.GetEvents(BindingFlags.Public | BindingFlags.Instance)
            .Where(e => e.DeclaringType!.Assembly.GetName().Name?.StartsWith("Avalonia", StringComparison.Ordinal) == false)
            .Select(e => e.Name).Order(StringComparer.Ordinal);
        return usual.Concat(own).Append("Loaded").FirstOrDefault(events.Contains);
    }

    private static IReadOnlyList<EventInfoItem> EventsOf(Type type)
    {
        var found = new Dictionary<string, EventInfoItem>();
        foreach (var info in type.GetEvents(BindingFlags.Public | BindingFlags.Instance))
        {
            var parameters = info.EventHandlerType?.GetMethod("Invoke")?.GetParameters();
            if (parameters is not [_, var args] || args.ParameterType.IsGenericType || args.ParameterType.IsNested)
                continue;
            var chain = new List<string>();
            for (var step = args.ParameterType; step is not null && step != typeof(object); step = step.BaseType)
                chain.Add(step.Name);
            found.TryAdd(info.Name, new EventInfoItem(info.Name, args.ParameterType.Namespace ?? "",
                args.ParameterType.Name, chain, Documentation.Event(info.DeclaringType!, info.Name)));
        }

        return found.Values.OrderBy(e => e.Name, StringComparer.Ordinal).ToList();
    }
}
