# Styria

Styria is a visual designer for [Avalonia](https://avaloniaui.net) XAML, written in C# on .NET 11.
Open an `.axaml` file, drag controls onto it, set their properties, handle their events, try the
result, and save. The file's own text is the document, so your comments and layout stay as you
wrote them.

<p align="center">
  <a href="https://github.com/CodeGator/Styria/actions/workflows/check.yml?query=branch%3Amain"><img alt="Check status" src="https://img.shields.io/github/actions/workflow/status/CodeGator/Styria/check.yml?branch=main&style=flat-square&label=check&labelColor=0e2a2c&logo=github&logoColor=white"></a>
  <a href="https://github.com/CodeGator/Styria/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/CodeGator/Styria?style=flat-square&label=release&labelColor=0e2a2c&color=60c8b4"></a>
  <a href="LICENSE"><img alt="License: GPL-3.0-or-later" src="https://img.shields.io/badge/license-GPL--3.0--or--later-60c8b4?style=flat-square&labelColor=0e2a2c"></a>
  <br>
  <img alt="Runs on Windows x64" src="https://img.shields.io/badge/runs%20on-Windows%20x64-60c8b4?style=flat-square&labelColor=0e2a2c">
  <img alt="Written in C# on .NET 11" src="https://img.shields.io/badge/written%20in-C%23%20%C2%B7%20.NET%2011-60c8b4?style=flat-square&labelColor=0e2a2c&logo=dotnet&logoColor=white">
  <img alt="For Avalonia 12" src="https://img.shields.io/badge/for-Avalonia%2012-60c8b4?style=flat-square&labelColor=0e2a2c">
  <img alt="Updates are signed" src="https://img.shields.io/badge/updates-signed-60c8b4?style=flat-square&labelColor=0e2a2c">
</p>

![The designer with a form open and its Badge control selected](docs/images/designer.png)

## Features

- **Design by dragging**: controls from the Toolbox onto the canvas or the tree, and around on
  both. Select several at once to move, nudge, copy, delete, line up and size them together.
  Handles resize the selected control; moving and resizing snap to the edges and centres of what is
  around, with guides to show it. Cut, copy, paste and duplicate work, with undo.
- **Your own project's controls**: a file inside a project is drawn with that project's controls,
  data types and `App.axaml` resources and styles. The Toolbox lists them, and the controls of the
  packages the project uses.
- **A property grid** with every property of the selected control, including attached ones such as
  `Grid.Row`, and an Events tab. Double-click an event to write its handler into the `.axaml.cs`
  file.
- **XAML and C# editors** that suggest control names, properties, events and values as you type,
  and mark errors on their lines. The Code tab also suggests C# and marks the compiler's errors.
- **Preview** the design as it will run, in light or dark and at phone, tablet, laptop or desktop
  sizes.
- **Run your app** from the designer, or just the form being edited, with its handlers running.
- **Nothing is lost**: unsaved work is kept aside and offered back after a crash, and a change made
  to the file outside Styria is noticed, never overwritten without asking.
- **Updates itself**: Help > Check for updates finds a newer release, and Update now installs it
  and starts Styria again with your form open. Only releases signed by the owner are installed.

## Screenshots

**Try the design as it will run, in light or dark and at several window sizes**

![The Preview tab showing the notes form](docs/images/preview.png)

**Or edit the XAML directly: clicking in the text selects the control, and the control's element is lit up**

![The XAML tab showing the form's XAML with the Badge element lit](docs/images/xaml.png)

## Getting started

Each release on the [Releases page](https://github.com/CodeGator/Styria/releases) has a Windows
installer (`.msi`) and a portable zip. Installed copies can update themselves.

To build it yourself you need the .NET 11 SDK:

```powershell
dotnet run --project src/Styria.App -- samples/sign-in.axaml
```

`samples/Notes` is a small project with a control of its own, to see how a project's controls are
drawn. Build it first, and restart the designer after a rebuild:

```powershell
dotnet build samples/Notes
dotnet run --project src/Styria.App -- samples/Notes/MainWindow.axaml
```

Press F1 in Styria, or choose Help > User guide, for the user guide. The first time you start
Styria it offers a short welcome tour.

**Open only projects you trust:** drawing a file runs the project's code, and building runs its
MSBuild targets. So the first time you open a file of a project, Styria shows it as plain XAML,
without building or running anything, until you choose **Trust this folder**. Trusted folders are
kept in `%AppData%\CodeGator\Styria\trusted.json`. The project must use Avalonia 12.

## Feedback

The most useful help is to try Styria on your own forms and report what goes wrong on the
[Issues page](https://github.com/CodeGator/Styria/issues), with the `.axaml` file when you can share
it.

## Development

```powershell
dotnet test
```

| Project | Job |
|---|---|
| `Styria.Model` | The document and edits to it; no Avalonia |
| `Styria.Preview` | Draws a copy and traces each control back to its element |
| `Styria.PropertyGrid` | A property grid that knows only the lines it is given |
| `Styria.Code` | Reads code-behind, adds handlers to it, builds and runs, and updates |
| `Styria.App` | Tree, canvas and attribute panel |
| `Styria.Tests` | Round trips, hostile files, selection |

Releases are made as `CLAUDE.md` describes. `tools/make_icon.py` draws the icon, and
`Styria --screenshot <png> <design|preview|xaml|code> <file> [element]` takes the pictures above.

### Not yet

- A preview in its own process: a control that crashes hard takes the designer with it.
- Placing by coordinates or grid cell (a drop into a `Grid` or `Canvas` just goes last).

## License

Styria is free software under the [GNU General Public License, version 3 or later](LICENSE),
without any warranty.

The toolbox's icons are Phosphor Icons (MIT), built in; see `src/Styria.App/Assets/`.

Copyright © 2026 CodeGator.
