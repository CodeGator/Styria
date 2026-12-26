using System.Text;
using Styria.App;

namespace Styria.Tests;

public class RecoveryStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("styria-recovery").FullName;
    private readonly string _form;
    private readonly RecoveryStore _store;

    private static readonly byte[] Saved = Bytes("<Window />");
    private static readonly byte[] SavedCode = Bytes("class A;");

    private string BackupFile => _store.FileFor(_form);

    public RecoveryStoreTests()
    {
        _form = Path.Combine(_folder, "Form.axaml");
        File.WriteAllText(_form, "<Window />");
        _store = new RecoveryStore(Path.Combine(_folder, "recovery"));
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Unsaved_work_is_put_aside_and_read_back()
    {
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);

        var backup = _store.Waiting(_form, Saved, SavedCode);
        Assert.NotNull(backup);
        Assert.Equal(Bytes("<Window Title='x' />"), backup.Xaml);
        Assert.Null(backup.Code);
        Assert.Equal(Backup.Hash(Saved), backup.XamlWas);
    }

    [Fact]
    public void Work_that_is_unchanged_since_it_was_put_aside_is_not_written_again()
    {
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);
        File.Delete(BackupFile);
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);
        Assert.False(File.Exists(BackupFile));

        _store.Keep(_form, Bytes("<Window Title='y' />"), null, Saved, SavedCode);
        Assert.True(File.Exists(BackupFile));
    }

    [Fact]
    public void A_backup_this_store_wrote_goes_once_nothing_is_unsaved()
    {
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);
        Assert.True(File.Exists(BackupFile));

        _store.Keep(_form, Saved, null, Saved, SavedCode);
        Assert.False(File.Exists(BackupFile));
    }

    [Fact]
    public void A_backup_another_store_wrote_is_not_removed_by_saving()
    {
        new RecoveryStore(Path.Combine(_folder, "recovery"))
            .Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);

        _store.Keep(_form, Saved, null, Saved, SavedCode);
        _store.ForgetKept();
        Assert.True(File.Exists(BackupFile));
    }

    [Fact]
    public void Unsaved_code_alone_is_kept_and_the_kept_backup_can_be_forgotten()
    {
        _store.Keep(_form, Saved, Bytes("class B;"), Saved, SavedCode);
        var backup = _store.Waiting(_form, Saved, SavedCode);
        Assert.Null(backup?.Xaml);
        Assert.Equal(Bytes("class B;"), backup?.Code);

        _store.ForgetKept();
        Assert.False(File.Exists(BackupFile));
    }

    [Fact]
    public void Work_that_reached_the_files_after_all_is_nothing_to_recover_and_is_cleared()
    {
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);

        // The file now holds what was kept.
        Assert.Null(_store.Waiting(_form, Bytes("<Window Title='x' />"), SavedCode));
        Assert.False(File.Exists(BackupFile));
    }

    [Fact]
    public void Discarding_removes_the_backup_and_none_waits_for_another_file()
    {
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);
        Assert.Null(_store.Waiting(Path.Combine(_folder, "Other.axaml"), Saved, SavedCode));

        _store.Discard(_form);
        Assert.False(File.Exists(BackupFile));
    }

    [Fact]
    public void The_newest_backup_of_a_file_that_still_exists_is_offered_at_start()
    {
        Assert.Null(_store.Newest());
        var gone = Path.Combine(_folder, "Gone.axaml");
        File.WriteAllText(gone, "<Window />");
        _store.Keep(gone, Bytes("<Window Title='old' />"), null, Saved, SavedCode);
        File.Delete(gone);
        _store.Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode);

        Assert.Equal(_form, _store.Newest()?.Path);
    }

    [Fact]
    public void A_file_changed_since_the_work_began_is_noticed()
    {
        Assert.False(RecoveryStore.Changed(_form, Saved, Backup.Hash(Saved)));
        Assert.True(RecoveryStore.Changed(_form, Saved, Backup.Hash(Bytes("other"))));
        Assert.False(RecoveryStore.Changed(_form, null, "anything"));
    }

    [Fact]
    public void A_backup_that_cannot_be_written_says_so()
    {
        // A file where the folder should be.
        var blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, "");
        Assert.ThrowsAny<IOException>(() => new RecoveryStore(blocked)
            .Keep(_form, Bytes("<Window Title='x' />"), null, Saved, SavedCode));
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
}
