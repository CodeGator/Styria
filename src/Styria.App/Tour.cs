namespace Styria.App;

/// <summary>This enum is what the welcome tour can point at.</summary>
public enum TourSpot
{
    /// <summary>This value points at nothing, so the card is in the middle of the window.</summary>
    None,

    /// <summary>This value points at the menu bar.</summary>
    Menu,

    /// <summary>This value points at the toolbar.</summary>
    Toolbar,

    /// <summary>This value points at the form being designed, as it is drawn.</summary>
    Form,

    /// <summary>This value points at the tabs that choose between Design, Preview, XAML and Code.</summary>
    Views,

    /// <summary>This value points at the Toolbox panel.</summary>
    Toolbox,

    /// <summary>This value points at the Tree panel.</summary>
    Tree,

    /// <summary>This value points at the Properties panel.</summary>
    Properties,

    /// <summary>This value points at the Events panel.</summary>
    Events,

    /// <summary>This value points at the Problems panel.</summary>
    Problems,
}

/// <summary>This enum is what the user asked of the tour.</summary>
public enum TourMove
{
    /// <summary>This value goes back a card.</summary>
    Back,

    /// <summary>This value goes on to the next card, or finishes after the last.</summary>
    Next,

    /// <summary>This value leaves the tour.</summary>
    Finish,
}

/// <summary>This record is one card of the welcome tour.</summary>
/// <param name="InForm">Whether the card needs the example form open; the others come first.</param>
/// <param name="Spot">What it points at.</param>
/// <param name="Title">The card's heading.</param>
/// <param name="Text">What it says. Paragraphs are separated by a blank line.</param>
public sealed record TourStep(bool InForm, TourSpot Spot, string Title, string Text);

/// <summary>This class holds the welcome tour: what it says, in order, and the form it is shown on.</summary>
public static class Tour
{
    /// <summary>This field lists the cards of the tour.</summary>
    public static readonly IReadOnlyList<TourStep> Steps =
    [
        new(false, TourSpot.None, "Welcome to Styria",
            "Styria is a visual designer for Avalonia forms. You draw a form, and Styria writes its XAML, "
            + "and the other way round.\n\nThis tour takes about a minute. You can leave it at any time with "
            + "Esc, and bring it back from Help > Welcome tour."),
        new(false, TourSpot.Menu, "Start here",
            "Choose File > Open… to pick an .axaml file, or File > New to start a window or a user control.\n\n"
            + "Next, the tour opens a small example form. It is deleted when the tour ends, and nothing of yours is changed."),
        new(true, TourSpot.Form, "The form",
            "This is the form, drawn as it will look. Click a control to select it, drag it to move it, and "
            + "drag a handle to resize it."),
        new(true, TourSpot.Views, "The views",
            "Design is where you work on the form. Preview tries it out as a user would. XAML shows the "
            + "file itself, and you can type in it. Code appears for a form that has code behind it."),
        new(true, TourSpot.Toolbox, "The toolbox",
            "Every control you can add is here. Click one to add it to the form, or drag it to where it should "
            + "go. A project's own controls are listed too, once you trust the project."),
        new(true, TourSpot.Tree, "The tree",
            "The form's controls, inside one another as they are in the file. Pick one here to select it, "
            + "or drag one to move it into another."),
        new(true, TourSpot.Properties, "Properties",
            "The selected control's properties show here, ready to change. A property you have set is marked, "
            + "and what the chosen one does is said at the foot of the panel."),
        new(true, TourSpot.Events, "Events",
            "Double-click an event to make a handler for it in the form's code, or pick a method that is "
            + "already there."),
        new(true, TourSpot.Toolbar, "Save, undo and run",
            "Save, Undo and Redo are here, and the green buttons run your app or just this form. "
            + "Running saves and builds first."),
        new(true, TourSpot.Problems, "Problems",
            "Mistakes in the XAML and the code, and errors from a build, are listed here. Double-click one "
            + "to go to its line."),
        new(true, TourSpot.Menu, "That's the tour",
            "The user guide (F1) explains everything in detail. File > Preferences… (or the gear on the "
            + "toolbar) chooses the theme.\n\nTake this tour again any time from Help > Welcome tour."),
    ];

    /// <summary>This constant is the XAML of the example form the tour opens.</summary>
    public const string Example = """
        <Window xmlns="https://github.com/avaloniaui"
                Width="400" Height="300" Title="Welcome">
          <StackPanel Margin="16" Spacing="8">
            <TextBlock Text="Welcome to Styria" FontSize="20"/>
            <TextBox Watermark="Your name"/>
            <Button Content="Say hello"/>
          </StackPanel>
        </Window>
        """;

    /// <summary>This constant is the id of the example's button, which the tour selects.</summary>
    public const int ExampleButton = 4;
}
