namespace Styria.App;

/// <summary>This record is a part of the user guide.</summary>
/// <param name="Title">Its heading, and its line in the contents.</param>
/// <param name="Text">
/// Paragraphs. One starting "## " is a subheading, and one starting "• " an item of a list.
/// </param>
/// <param name="Picture">The name of a picture in docs/images to show under it.</param>
public sealed record GuideSection(string Title, string[] Text, string? Picture = null);

/// <summary>This class holds what the user guide says.</summary>
/// <remarks>It is to be kept in step with the program.</remarks>
public static class UserGuide
{
    /// <summary>This constant is the title of the section on the keys and the mouse.</summary>
    public const string KeysTitle = "Keyboard and mouse";

    /// <summary>This field lists the keys and the mouse, and what they do.</summary>
    /// <remarks>It is the last section of the guide.</remarks>
    public static readonly (string Key, string Does)[] Shortcuts =
    [
        ("F1", "Open this guide"),
        ("Ctrl+N", "New window"),
        ("Ctrl+O", "Open a file"),
        ("Ctrl+S", "Save"),
        ("Ctrl+Shift+S", "Save as"),
        ("Ctrl+Z", "Undo"),
        ("Ctrl+Y", "Redo"),
        ("Ctrl+X", "Cut the selected controls"),
        ("Ctrl+C", "Copy the selected controls"),
        ("Ctrl+V", "Paste"),
        ("Ctrl+D", "Duplicate the selected controls"),
        ("Delete", "Delete the selected controls"),
        ("Arrow keys", "Nudge a control that is free to move (with Shift, by ten)"),
        ("F5", "Run app"),
        ("F6", "Run form"),
        ("Shift+F5", "Stop what is running"),
        ("Ctrl+Space", "Ask for suggestions in the XAML or Code editor"),
        ("Esc", "Cancel a drag"),
        ("Click", "Select a control on the design or in the Tree"),
        ("Ctrl+click or Shift+click", "Add a control to the selection, or take it out (Shift+click in the Tree selects a range)"),
        ("Double-click", "On the design, handle the control's usual event"),
        ("Drag", "Move a control, resize it by a handle, or drop one from the Toolbox"),
        ("Alt while dragging", "Move or resize without snapping"),
    ];

    /// <summary>This field lists the sections of the guide.</summary>
    public static readonly GuideSection[] Sections =
    [
        new("Getting started",
        [
            "Styria is a visual designer for Avalonia user interfaces. You drag controls onto a window, set their properties, handle their events and run the result. Press F1 at any time to open this guide.",
            "What you edit are your project's own .axaml and .axaml.cs files. There is no other format: an edit replaces only the characters it has to, so your comments and layout stay as you wrote them.",
            "## Opening a file",
            "Choose File > Open… and pick an .axaml file. If it belongs to a project, it is drawn with that project's controls, data types and the resources and styles of its App.axaml. Build the project first, and restart the designer after a rebuild to use the new build. The project must use Avalonia 12.",
            "To start a new form, choose File > New > Window… or User control…. Inside a project it is made with its code-behind.",
            "Open only projects you trust: drawing a file runs the project's code, and building runs the project's own build steps. A project you have not trusted is shown as plain XAML, with nothing built or run, until you choose Trust this folder in the bar above the design.",
        ]),
        new("The window",
        [
            "In the middle are four tabs:",
            "• Design: Select, drop, move and resize controls.",
            "• Preview: Use the form as it would run.",
            "• XAML: Edit the file's text.",
            "• Code: Edit the code-behind. The tab is there when the file has a .axaml.cs beside it.",
            "Around them are panels, which you can drag by their tab to new places, split, float or close:",
            "• Toolbox: The controls you can add.",
            "• Project: The forms of the project. Double-click one to open it.",
            "• Tree: The controls of the form, as they are nested.",
            "• Properties: The properties of the selected control.",
            "• Events: The events of the selected control.",
            "• Problems: Every error there is to know of.",
            "View closes or brings back a panel, and View > Reset layout puts them all back as they began. The layout is remembered. The line at the bottom says what has just happened, and counts the errors.",
        ], "designer"),
        new("Adding and moving controls",
        [
            "The Toolbox has Layouts, which hold other controls, and Controls. Point at a picture to see its name. Selecting a control lights up its kind.",
            "• Click: Adds the control inside the selected panel, or after the selected control.",
            "• Drag: Drop it on the design or in the Tree. A mark shows where it would go.",
            "• Move: Drag a control that is already there. In a Grid, Canvas, Border or window it moves by its margin, cell or Canvas position. In a panel that lines controls up, it changes their order.",
            "• Resize: Drag one of the handles of the selected control.",
            "• Another place: Drag it in the Tree, or on the design, into another panel. Esc cancels.",
            "While you move or resize, guides show when you line up with the edges and centres of what is around, or are a standard gap away, and the control snaps there. Hold Alt to move freely.",
        ]),
        new("Selecting and arranging",
        [
            "Click a control on the design or in the Tree. To select several, Ctrl+click or Shift+click more. They move, nudge, copy and delete together, and a property you set is set on all that have it.",
            "The Format menu, also on the right-click menu, works on several controls. The one clicked last is the one the others follow.",
            "• Align: Lefts, Centers, Rights, Tops, Middles or Bottoms.",
            "• Make same size: Width, Height or both.",
            "Cut, Copy, Paste, Duplicate and Delete are in the Edit menu and the right-click menu. Undo and Redo step through your changes.",
        ]),
        new("Properties",
        [
            "The Properties panel lists every property of the selected control, including those it takes from the panel it is in, such as Grid.Row. Those you have set are in bold.",
            "• Finding one: Type in Search, or press A–Z to list them by name instead of by group.",
            "• Setting one: Choose from the list, tick the box, or type a value and press Enter. A binding or resource, written {like this}, is edited as text.",
            "• Resetting one: Right-click its name and choose Reset, to take it out of the file.",
            "• Help: What the chosen property does is said at the foot of the panel.",
            "A Grid's rows and columns are properties too: select the Grid and set RowDefinitions and ColumnDefinitions. Then drag controls into the cells.",
        ]),
        new("Events and code",
        [
            "Double-click a control on the design to handle what it is mostly used for, such as a button's Click. The Events tab lists all it can raise: double-click one to make a handler, or type a name. Saving writes the method into the .axaml.cs file. Methods are never removed.",
            "The Code tab edits that file. It suggests as you type, once the project has been read, and marks the compiler's errors on their lines.",
            "If the XAML names a handler the code no longer has, you are warned. You can use a method that was renamed, pick another, create it, or remove it from the XAML.",
        ]),
        new("Editing XAML",
        [
            "The XAML tab is an editor. What you type shows in the design when you pause, and clicking in the text selects that control. It suggests control names, properties, events and their values.",
            "While the text has an error, its line is marked, the design shows the last version that worked, and it can't be edited until the text is put right.",
        ]),
        new("Preview and running",
        [
            "The Preview tab draws the form for use: buttons can be pressed and boxes take text. Choose a light or dark theme, and a phone, tablet, laptop, desktop or custom size. Nothing you do there changes the file, and your event handlers aren't run.",
            "To run your own code, use the Run menu or the toolbar. Both save and build first.",
            "• Run app: Starts your application. It is off for a library.",
            "• Run form: Opens only the form you are editing, without the data your app's startup gives it. The form needs a constructor with no parameters.",
            "• Stop: Ends what was started. What the app writes to the console shows in the status line.",
        ], "preview"),
        new("Your own and library controls",
        [
            "The Toolbox also lists, under Project, the controls and user controls of the form's project and of the projects it refers to. Controls from packages are listed under each package's name; include the library's theme in App.axaml as it asks.",
            "Right-click one to hide it. View > Show hidden controls brings them back.",
        ]),
        new("Files and saving",
        [
            "A dot in the title marks unsaved changes. Closing, or opening another file, asks whether to save them. Save writes both the XAML and the code-behind, and then builds the project in the background; the build's errors are marked in the editors.",
            "The welcome tour dims the window and points at one part at a time, with a card that says what it is for. Use Next and Back, or the arrow keys and Enter; Esc leaves. It opens a small example form, which is deleted when the tour ends, and the form you had open comes back. It starts by itself the first time Styria runs. To see it again, choose Help > Welcome tour, or open File > Preferences…, where you can also choose to have it shown the next time Styria starts, or show it now.",
            "File > Preferences… (or the gear on the toolbar) chooses the theme of the designer itself: light, dark, or the same as the system. It is tried as soon as it is picked, kept when you press OK, and undone by Cancel. It doesn't change a form's own theme, which the Preview theme list shows.",
            "File > Save As… writes a copy under a new name, with its class renamed to match, and goes on with the copy.",
            "If a file changes outside the designer, it is reloaded. If you have unsaved changes too, you are asked which to keep.",
            "## After a crash",
            "While there are unsaved changes, a copy is kept in the designer's own folder. If the designer closed without saving them, it offers them back: Restore brings them back as unsaved changes, Discard deletes the copy, and Not now keeps it until you open that file again.",
        ]),
    ];
}
