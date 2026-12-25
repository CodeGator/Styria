# Styria

A prototype visual designer for Avalonia XAML, in C# on .NET 11.

It opens an `.axaml` file, draws it, selects a control by click or in the tree, changes its
attributes, adds, moves and deletes controls (with undo) and saves. Controls can be dragged from
the palette or around, on the canvas and in the tree. Ctrl+click, or Shift+click, selects several controls: they move, nudge, copy and delete
together, a property is set on all that have it, and the Format menu lines them up and sizes them
by the last one clicked. The selected control has
handles to resize it. Moving and resizing snap to the edges and centres of what is around, and to
a standard gap, with guides to show it; hold Alt to move freely. In a Grid, Canvas, Border or window, dragging a control moves it, by its
margin, cell or Canvas position; in a panel that lines controls up, it changes their order. Controls can be
cut, copied, pasted and duplicated from the Edit menu or a right-click, and the arrow keys nudge
one that is free to move (with Shift, by ten). The property grid on the right
lists every property of the selected control, including `Grid.Row` and the like. The file's text is the document: an edit replaces only the characters it
has to, so comments and layout stay.

```powershell
dotnet run --project src/Styria.App -- samples/sign-in.axaml
```

```powershell
dotnet test
```

Press F1 in the designer, or choose Help > User guide, for the user guide.

| Project | Job |
|---|---|
| `Styria.Model` | The document and edits to it; no Avalonia |
| `Styria.Preview` | Draws a copy and traces each control back to its element |
| `Styria.PropertyGrid` | A property grid that knows only the lines it is given |
| `Styria.Code` | Reads code-behind and adds handlers to it |
| `Styria.App` | Tree, canvas and attribute panel |
| `Styria.Tests` | Round trips, hostile files, selection |

A file inside a project is drawn with that project's controls, data types and `App.axaml`
resources and styles. Build the project first, and restart the designer after a rebuild. The
project must use Avalonia 12. `samples/Notes` is an example:

```powershell
dotnet build samples/Notes
```

```powershell
dotnet run --project src/Styria.App -- samples/Notes/MainWindow.axaml
```

The XAML tab is an editor. What you type shows in the design when you pause, and clicking in
the text selects that control. It suggests control names, properties, events and their values
as you type; Ctrl+Space asks for them.

When there is a `.axaml.cs` file, the Code tab edits it. Double-clicking an event goes to its
handler there. Errors are marked on their lines in both editors; while the XAML has one, the
design shows the last version that worked. Once the project has been read, the Code tab also
suggests as you type and marks the compiler's errors. Reading it runs the project's source
generators.

After a save that changed something, the project is built in the background and the build's
errors are marked in the editors. The form keeps using the build it first loaded until the
designer is restarted.

Run app saves, builds and starts your app, and Stop ends it. It is off for a library. This is where event handlers run; the
status bar shows what the app writes to the console.

The Project panel lists the forms of the project the open file is in; double-click one to open
it. The Toolbox, Project, Tree, Properties, Events and Problems panels can be dragged, split, floated and
closed. View brings them back or resets the layout, which is remembered between runs. Design,
Preview, XAML and Code stay in the middle. Problems lists every error; double-click one to go to it.

The Toolbox also lists, under Project, the controls of the open file's project and of the
projects it refers to, as they were last built when the designer first loaded them. Controls of
the packages the project refers to are listed under each package's name; include the library's
theme in App.axaml as it asks. Right-click an entry to hide it, and View brings hidden ones back.

File > New makes a window or user control, with code-behind when it is in a project. Save As
writes a copy under a new name, with its class renamed to match, and goes on with the copy.

Run form opens just the form being edited, in a small app written to a folder of your own under Styria's local application data, which
also works for a form in a library. It starts the Application of the project, or of a project
that uses it, so that its styles are there. The form needs a constructor with no parameters.

The Preview tab runs the design as you would use it, in light or dark and at phone, tablet,
laptop, desktop or custom sizes. Event handlers aren't run there.

Double-click a control on the design to handle what it is mostly used for, such as a button's
Click. The Events tab lists what the selected control can raise. Double-click an event to make a
handler, or type a name; saving writes the method into the `.axaml.cs` file. Methods are never
removed.

If the XAML names a handler the code no longer has, you are warned. A method that was renamed
while the designer was open, and is otherwise unchanged, is offered as the replacement; otherwise
you can pick another method, create it, or remove it from the XAML.

While there are unsaved changes a copy is kept in the designer's own folder, and offered back if
it closed without saving them. A dot in the title marks unsaved changes; closing, or opening another file, asks whether to save
them. If the file changes outside the designer, it is
reloaded, or if you have unsaved changes you are asked which to keep. Saving never replaces an
outside change without asking.

**Open only projects you trust:** drawing a file runs the project's code, and building runs its MSBuild targets. So the first time you open a file of a project, Styria shows it as plain XAML, without building or running anything, until you choose **Trust this folder**. Trusted folders are kept in `%AppData%\Styria\trusted.json`.

## Not yet

- A preview in its own process: a control that crashes hard takes the designer with it.
- Placing by coordinates or grid cell (a drop into a `Grid` or `Canvas` just goes last).

## License

Copyright © 2026 CodeGator. Styria is free software under the
[GNU General Public License, version 3 or later](LICENSE), without any warranty.

The toolbox's icons are Phosphor Icons (MIT), built in; see `src/Styria.App/Assets/`.
