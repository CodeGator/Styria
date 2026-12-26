using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class keeps unsaved work aside as it is done, and offers it back after a crash.</summary>
public sealed partial class MainWindow
{
    private readonly DispatcherTimer _backupTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    private Backup? _offer;
    private bool _offering;

    private RecoveryStore? _recovery;

    /// <summary>This property gets the store where backups are kept.</summary>
    /// <remarks>There are no backups when the designer has nowhere to keep its own files.</remarks>
    private RecoveryStore? Recovery =>
        _recovery ??= _layoutFile is null ? null : new RecoveryStore(Path.Combine(Path.GetDirectoryName(_layoutFile)!, "recovery"));

    /// <summary>This method puts the unsaved work aside as it is now.</summary>
    /// <remarks>Once the work is saved, it removes the backup instead.</remarks>
    public void BackUp()
    {
        if (Recovery is not { } store || _path is null || _document is null)
            return;
        try
        {
            // What has just been typed counts, though the design hasn't caught up with it.
            var xaml = _document.Encode(_xamlTimer.IsEnabled ? _xaml.Text : _draft ?? _document.Text);
            store.Keep(_path, xaml, CodeDirty ? EncodeCode(_codeText!) : null, _saved, _codeSaved);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.EncoderFallbackException)
        {
            _status.Text = $"Could not keep a recovery copy: {e.Message}";
        }
    }

    private void SetUpRecovery()
    {
        if (Recovery is not { } store)
            return;
        _backupTimer.Tick += (_, _) => BackUp();
        _backupTimer.Start();
        Dispatcher.UIThread.UnhandledException += BackUpOnFailure;
        Closed += (_, _) =>
        {
            _backupTimer.Stop();
            Dispatcher.UIThread.UnhandledException -= BackUpOnFailure;
        };
        Opened += (_, _) => Dispatcher.UIThread.Post(async () => await OfferRecovery());
        if (_path is null)
            _offer = store.Newest();
    }

    // The last chance before the designer goes down; the failure is left to take its course.
    private void BackUpOnFailure(object sender, DispatcherUnhandledExceptionEventArgs e) => BackUp();

    /// <summary>This method notes that a file just opened has work waiting for it.</summary>
    private void LookForBackup()
    {
        if (_offering || Recovery is not { } store || _path is null)
            return;
        _offer = store.Waiting(_path, _saved, _codeSaved);
        if (_offer is not null && IsVisible)
            Dispatcher.UIThread.Post(async () => await OfferRecovery());
    }

    private async Task OfferRecovery()
    {
        if (_offering || _offer is not { } backup || Recovery is not { } store)
            return;
        _offering = true;
        try
        {
            _offer = null;
            var changed = RecoveryStore.Changed(backup.Path, backup.Xaml, backup.XamlWas)
                || RecoveryStore.Changed(backup.Path + ".cs", backup.Code, backup.CodeWas);
            var answer = await Choose("Recover unsaved changes",
                $"Changes to {Path.GetFileName(backup.Path)} from {backup.Time:g} were not saved.\n{backup.Path}"
                + (changed ? "\n\nThe file has changed since then. Saving what is restored replaces what is there now." : ""),
                ("_Restore", Recover.Restore, true, false), ("_Discard", Recover.Discard, false, false),
                ("Not now", Recover.Later, false, true));
            if (answer == Recover.Discard)
                store.Discard(backup.Path);
            else if (answer == Recover.Restore)
                Restore(backup, store.FileFor(backup.Path));
        }
        finally
        {
            _offering = false;
        }
    }

    /// <summary>This method brings the kept work back as unsaved changes.</summary>
    /// <param name="backup">The kept work.</param>
    /// <param name="file">The path of the form.</param>
    /// <remarks>Undo goes back to the file.</remarks>
    private void Restore(Backup backup, string file)
    {
        if (!string.Equals(backup.Path, _path, StringComparison.OrdinalIgnoreCase))
            Open(backup.Path);
        if (!string.Equals(backup.Path, _path, StringComparison.OrdinalIgnoreCase) || _document is null)
            return;
        try
        {
            var complete = true;
            if (backup.Code is { } code)
            {
                if (_codeText is null)
                {
                    complete = false;
                }
                else
                {
                    using var reader = new StreamReader(new MemoryStream(code), true);
                    SetCode(reader.ReadToEnd());
                    ScanCode();
                }
            }

            if (backup.Xaml is { } xaml)
            {
                using var reader = new StreamReader(new MemoryStream(xaml), true);
                var text = reader.ReadToEnd();
                _typing = false;
                _xaml.SetText(text);
                ApplyXaml(text);
            }

            ShowMissing();
            ShowTitle();
            ShowProperties();
            // From here it is this window's, to be kept up to date and removed once saved.
            if (complete)
                Recovery?.Adopt(file);
            _status.Text = complete
                ? "Restored your unsaved changes. Not saved."
                : "Restored the XAML. The code-behind file is gone, so its copy is still kept.";
            if (complete)
                BackUp();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or System.Text.DecoderFallbackException)
        {
            _status.Text = $"Could not restore: {e.Message}";
        }
    }

    private enum Recover { Later, Restore, Discard }
}
