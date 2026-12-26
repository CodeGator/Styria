using Avalonia.Controls;
using Avalonia.Threading;
using Styria.Code;

namespace Styria.App;

// Updating Styria: the window that checks, handing an installer to the helper, and saying how it went.
public sealed partial class MainWindow
{
    /// <summary>This property is how the last update went, when this start is the one after it.</summary>
    /// <remarks>It is null at any other start.</remarks>
    public UpdateReport? Updated { get; set; }

    /// <summary>This method opens the update window, and installs what it downloads.</summary>
    /// <returns>A task that ends once the window has closed, or the helper has started.</returns>
    /// <remarks>The program closes for the helper, after asking about unsaved changes.</remarks>
    public async Task CheckForUpdates()
    {
        var ready = await new UpdateWindow().ShowDialog<ReadyUpdate?>(this);
        if (ready is null)
            return;
        if (!await MayDiscard())
        {
            UpdateDownload.Discard(ready.Folder);
            return;
        }

        try
        {
            UpdateInstall.Launch(ready, _path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            CrashLog.Write(e, "The helper that installs an update could not be started");
            UpdateDownload.Discard(ready.Folder);
            _status.Text = $"The update could not be started: {e.Message}";
            return;
        }

        // The helper waits for this program to end.
        _closing = true;
        Close();
    }

    private void SetUpUpdate() =>
        Opened += (_, _) =>
        {
            if (Updated is { } report)
                Dispatcher.UIThread.Post(async () => await ShowUpdated(report));
        };

    private async Task ShowUpdated(UpdateReport report)
    {
        var (title, message) = report.Outcome switch
        {
            "Installed" => ("Styria is up to date", $"Styria was updated to version {report.Version}."),
            "RestartNeeded" => ("Restart Windows", $"Styria was updated to version {report.Version}, but Windows has to restart to finish."),
            "Cancelled" => ("Update cancelled", "The update was cancelled, so Styria was not changed."),
            _ => ("Update failed", $"Styria was not updated. {report.Why}\n\nThe installer's own account is in {report.Log}."),
        };
        _status.Text = message.Split('\n')[0];
        // Said once, and not for the plain success, which the status line is enough for.
        if (report.Outcome != "Installed")
            await Choose(title, message, ("OK", true, true, true));
    }
}
