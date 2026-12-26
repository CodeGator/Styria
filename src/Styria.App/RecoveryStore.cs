namespace Styria.App;

/// <summary>
/// The folder where unsaved work is kept aside, and what one window has put there. Only a backup
/// this store wrote is ever removed by it for being saved; others are left to be offered.
/// </summary>
public sealed class RecoveryStore(string folder)
{
    /// <summary>The backup written here and so removable, and what is in it.</summary>
    private (string File, string What)? _kept;

    /// <summary>Where the backup of a form is kept.</summary>
    /// <param name="path">The path of the form.</param>
    /// <returns>The path of the backup.</returns>
    public string FileFor(string path) => Backup.FileFor(folder, path);

    /// <summary>The newest backup of a file that still exists and is not another running designer's.</summary>
    /// <returns>The newest backup, or null if there is none.</returns>
    public Backup? Newest()
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.json").Select(Backup.Read).OfType<Backup>()
                    .Where(b => File.Exists(b.Path) && !b.IsAnothers()).MaxBy(b => b.Time)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Puts the unsaved work on a file aside as it now is, or removes what was put aside once
    /// nothing is unsaved. What has not changed since it was last put aside is not written again.
    /// </summary>
    /// <param name="xaml">The XAML as it now is.</param>
    /// <param name="code">The code-behind as it now is, or null if it has no unsaved changes.</param>
    /// <param name="xamlSaved">The XAML as last read or written, for what is unsaved to be told from it.</param>
    /// <param name="codeSaved">The same for the code-behind.</param>
    /// <param name="path">The path of the form.</param>
    /// <exception cref="IOException">The backup could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The backup could not be written.</exception>
    public void Keep(string path, byte[] xaml, byte[]? code, byte[] xamlSaved, byte[] codeSaved)
    {
        var file = FileFor(path);
        byte[]? changedXaml = xaml.AsSpan().SequenceEqual(xamlSaved) ? null : xaml;
        if (changedXaml is null && code is null)
        {
            Forget(file);
            return;
        }

        var what = (changedXaml is null ? "" : Backup.Hash(changedXaml)) + " " + (code is null ? "" : Backup.Hash(code));
        if (_kept == (file, what))
            return;
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        new Backup(path, changedXaml, code, Backup.Hash(xamlSaved), Backup.Hash(codeSaved), DateTime.Now,
            me.Id, me.StartTime.Ticks).Write(file);
        _kept = (file, what);
    }

    /// <summary>From now on this store keeps the backup in a file up to date and removes it once saved.</summary>
    /// <param name="file">The path of the backup.</param>
    public void Adopt(string file) => _kept = (file, "");

    /// <summary>Removes the backup this store wrote, if any, as what it held is now saved.</summary>
    public void ForgetKept()
    {
        if (_kept is { } kept)
            Forget(kept.File);
    }

    /// <summary>The backup waiting for a file that has just been opened, if there is work in it that is not already in the files.</summary>
    /// <param name="path">The path of the form.</param>
    /// <param name="xamlSaved">The XAML as it is on disk.</param>
    /// <param name="codeSaved">The code as it is on disk.</param>
    /// <returns>The backup, or null if there is none.</returns>
    public Backup? Waiting(string path, byte[] xamlSaved, byte[] codeSaved)
    {
        var file = FileFor(path);
        var found = Backup.Read(file) is { } read && !read.IsAnothers() ? read : null;
        // Work that reached the files after all is nothing to recover.
        if (found is { } backup && (backup.Xaml is null || backup.Xaml.AsSpan().SequenceEqual(xamlSaved))
            && (backup.Code is null || backup.Code.AsSpan().SequenceEqual(codeSaved)))
        {
            Delete(file);
            return null;
        }

        return found;
    }

    /// <summary>Gives up the work kept for a file, by the user's choice.</summary>
    /// <param name="path">The path of the form.</param>
    public void Discard(string path) => Delete(FileFor(path));

    /// <summary>Whether a file is other than it was when the work in the backup was begun.</summary>
    /// <param name="path">The path of the form.</param>
    /// <param name="kept">The code that was kept, or null.</param>
    /// <param name="was">A fingerprint of the file when the work began.</param>
    /// <returns>True if the file has changed; otherwise, false.</returns>
    public static bool Changed(string path, byte[]? kept, string was)
    {
        try
        {
            return kept is not null && File.Exists(path) && Backup.Hash(File.ReadAllBytes(path)) != was;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private void Forget(string file)
    {
        if (_kept?.File != file)
            return;
        Delete(file);
        _kept = null;
    }

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then it is offered again, which does no harm.
        }
    }
}
