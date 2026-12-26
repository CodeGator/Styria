using System.Diagnostics;
using Styria.Code;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class runs the user's own app, where its handlers do what they really do.</summary>
public sealed partial class MainWindow
{
    private readonly Button _runButton = new() { IsEnabled = false };
    private readonly Button _formButton = new() { IsEnabled = false };
    private readonly RunSession _run = new();
    private (string Project, DateTime Written)? _checked;
    private bool? _isProgram;

    /// <summary>This property is the check on whether the project is a program or a library.</summary>
    public Task Checking { get; private set; } = Task.CompletedTask;

    private static string AvaloniaVersion =>
        typeof(Avalonia.Application).Assembly.GetName().Version!.ToString(3);

    /// <summary>This property gets what the status line says.</summary>
    public string Status => _status.Text ?? "";

    private IntPtr WindowHandle => TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;

    /// <summary>This property is the run that is under way or last done.</summary>
    /// <remarks>It ends when the app does.</remarks>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>This method stops the app that is running, if there is one.</summary>
    public void StopApp()
    {
        try
        {
            _run.Stop();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _status.Text = $"Could not stop the app: {e.Message}";
        }
    }

    private void UpdateRunButtons()
    {
        var project = ProjectFile();
        (string, DateTime)? now = project is null ? null : (project, File.GetLastWriteTimeUtc(project));
        if (now != _checked)
        {
            _checked = now;
            _isProgram = null;
            if (project is not null)
                Checking = CheckAsync(project);
        }

        _stopButton.IsEnabled = _run.App is not null;
        if (_run.Busy)
            return;
        var name = Path.GetFileNameWithoutExtension(project);
        var form = ClassName;
        _runButton.IsEnabled = _isProgram == true;
        _formButton.IsEnabled = project is not null && form is not null;
        var none = _untrusted is not null ? "Trust this folder to build and run its project." : "This file is not part of a project.";
        Explain(_runButton, project is null ? none
            : _isProgram switch
            {
                true => $"Start {name}, as your users get it.",
                false => $"{name} is a library, so there is no app to start.",
                null => $"Looking at {name}…",
            });
        Explain(_formButton, project is null ? none
            : form is null ? "This file has no x:Class, so there is no form to run."
            : $"Open only {form[(form.LastIndexOf('.') + 1)..]}, without the data your app's startup gives it.");
    }

    /// <summary>This method gives a button a tip, so a disabled button still says why.</summary>
    /// <param name="button">The button.</param>
    /// <param name="tip">What to say.</param>
    private static void Explain(Button button, string tip)
    {
        ToolTip.SetShowOnDisabled(button, true);
        ToolTip.SetTip(button, tip);
    }

    private async Task CheckAsync(string project)
    {
        bool program;
        try
        {
            program = await Task.Run(() => ProjectRun.CanRunAsync(project));
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            program = false;
        }

        // Another project may have been opened meanwhile.
        if (_checked?.Project != project)
            return;
        _isProgram = program;
        UpdateRunButtons();
    }

    private void Run(bool formOnly)
    {
        if (Running.IsCompleted)
            Running = RunAsync(formOnly);
    }

    /// <summary>This method builds the project, then runs its app or just the form.</summary>
    /// <param name="formOnly">Open just the form being edited, not the app it is part of.</param>
    private async Task RunAsync(bool formOnly)
    {
        if (_path is null || ProjectFile() is not { } project)
            return;
        var name = Path.GetFileNameWithoutExtension(project);
        _run.Begin();
        _runButton.IsEnabled = _formButton.IsEnabled = false;
        try
        {
            var form = formOnly ? ClassName : null;
            if (formOnly && form is null)
                return;

            var what = form is null ? name : form[(form.LastIndexOf('.') + 1)..];

            // What runs is what is on screen: saved first, then built.
            ApplyTyping();
            if (Dirty)
                Save();
            if (Dirty)
                return;
            await Building;
            _status.Text = $"Building {what}…";
            var target = form is null
                ? project
                : await Task.Run(() => FormHost.CreateAsync(project, form, AvaloniaVersion));
            var errors = await Task.Run(() => ProjectBuild.RunAsync(target));
            ShowBuild(errors);
            if (errors.Count > 0)
                return;

            using var app = _run.Launch(target, line => Dispatcher.UIThread.Post(() => _status.Text = $"{what}: {line}"));
            _stopButton.IsEnabled = true;
            _status.Text = $"Running {what}.";
            using var closed = new CancellationTokenSource();
            var owner = WindowHandle;
            var centering = Task.Run(() => Centering.AppAsync(owner, app, closed.Token));
            await app.WaitForExitAsync();
            closed.Cancel();
            await centering;
            // Lines still being delivered are waited for, so that the last one isn't lost.
            app.WaitForExit();
            _status.Text = _run.Outcome(what, app.ExitCode);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _status.Text = $"Could not run {name}: {e.Message}";
        }
        finally
        {
            _run.End();
            UpdateButtons();
        }
    }
}
