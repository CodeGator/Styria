using Styria.Code;

namespace Styria.Tests;

public class DotnetRunnerTests
{
    private sealed class Fake(DotnetResult result) : IDotnetRunner
    {
        public IReadOnlyList<string>? Arguments { get; private set; }

        public Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
            CancellationToken cancel = default)
        {
            Arguments = arguments;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public async Task The_real_runner_gathers_both_streams_and_the_exit_code()
    {
        var result = await new DotnetRunner().RunAsync(Path.GetTempPath(), ["--version"], TimeSpan.FromSeconds(60));
        Assert.True(result.Succeeded);
        Assert.NotEmpty(result.Output.Trim());

        var failed = await new DotnetRunner().RunAsync(Path.GetTempPath(), ["not-a-command-of-dotnet"], TimeSpan.FromSeconds(60));
        Assert.False(failed.Succeeded);
        Assert.NotEqual(0, failed.ExitCode);
    }

    [Fact]
    public async Task A_run_that_outstays_its_limit_is_killed_and_said_to_be()
    {
        // Reading a project that does not exist ends quickly, so a limit of nothing is what runs out.
        var result = await new DotnetRunner().RunAsync(Path.GetTempPath(), ["--info"], TimeSpan.Zero);
        Assert.True(result.TimedOut);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task A_cancel_is_thrown()
    {
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DotnetRunner().RunAsync(Path.GetTempPath(), ["--info"], TimeSpan.FromSeconds(60), cancel.Token));
    }

    [Fact]
    public async Task A_build_that_times_out_says_so_without_a_real_dotnet()
    {
        var errors = await ProjectBuild.RunAsync("C:/x/App.csproj", new Fake(new DotnetResult(-1, "", "", true)));
        Assert.Contains("too long", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task A_failed_build_with_no_error_lines_says_what_dotnet_said()
    {
        var errors = await ProjectBuild.RunAsync("C:/x/App.csproj", new Fake(new DotnetResult(1, "", "\nNo SDK found.\n", false)));
        Assert.Equal("No SDK found.", Assert.Single(errors).Message);
    }

    [Fact]
    public async Task A_successful_build_has_no_errors() =>
        Assert.Empty(await ProjectBuild.RunAsync("C:/x/App.csproj", new Fake(new DotnetResult(0, "", "", false))));

    [Theory]
    [InlineData("Exe\n", 0, true)]
    [InlineData("WinExe", 0, true)]
    [InlineData("Library", 0, false)]
    [InlineData("Exe", 1, false)]
    public async Task A_program_is_told_from_a_library(string output, int code, bool program)
    {
        var fake = new Fake(new DotnetResult(code, output, "", false));
        Assert.Equal(program, await ProjectRun.CanRunAsync("C:/x/App.csproj", fake));
        Assert.Equal("msbuild", fake.Arguments![0]);
    }
}

public class ProjectPrepareTests
{
    private sealed class Counting(Func<DotnetResult> answer) : IDotnetRunner
    {
        public int Runs { get; private set; }

        public Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
            CancellationToken cancel = default)
        {
            Runs++;
            return Task.FromResult(answer());
        }
    }

    private static (string Folder, string Xaml) Project()
    {
        var folder = Directory.CreateTempSubdirectory("styria-prepare").FullName;
        File.WriteAllText(Path.Combine(folder, "App.csproj"), "<Project />");
        var xaml = Path.Combine(folder, "Form.axaml");
        File.WriteAllText(xaml, "<Window />");
        return (folder, xaml);
    }

    private static DotnetResult Says(string json) => new(0, json, "", false);

    [Fact]
    public async Task Where_the_assembly_goes_is_asked_once_until_the_project_file_changes()
    {
        var (folder, xaml) = Project();
        try
        {
            var runner = new Counting(() => Says("""{"Properties":{"TargetPath":"C:/x/App.dll","TargetFrameworks":""}}"""));
            await Styria.Preview.ProjectContext.PrepareAsync(xaml, runner);
            await Styria.Preview.ProjectContext.PrepareAsync(xaml, runner);
            Assert.Equal(1, runner.Runs);

            File.SetLastWriteTimeUtc(Path.Combine(folder, "App.csproj"), DateTime.UtcNow.AddMinutes(5));
            await Styria.Preview.ProjectContext.PrepareAsync(xaml, runner);
            Assert.Equal(2, runner.Runs);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task The_first_of_several_frameworks_is_the_one_asked_for()
    {
        var (folder, xaml) = Project();
        try
        {
            var runner = new Counting(() => Says("""{"Properties":{"TargetPath":"C:/x/App.dll","TargetFrameworks":"net11.0;net10.0"}}"""));
            await Styria.Preview.ProjectContext.PrepareAsync(xaml, runner);
            Assert.Equal(2, runner.Runs);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData(1, "", false, "could not read")]
    [InlineData(-1, "", true, "too long")]
    [InlineData(0, "not json", false, "could not read")]
    [InlineData(0, "{}", false, "could not read")]
    public async Task A_project_that_cannot_be_read_says_so(int code, string output, bool timedOut, string why)
    {
        var (folder, xaml) = Project();
        try
        {
            var runner = new Counting(() => new DotnetResult(code, output, "", timedOut));
            var failure = await Assert.ThrowsAsync<InvalidDataException>(() =>
                Styria.Preview.ProjectContext.PrepareAsync(xaml, runner));
            Assert.Contains(why, failure.Message);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task A_file_outside_any_project_needs_no_asking()
    {
        var folder = Directory.CreateTempSubdirectory("styria-prepare").FullName;
        try
        {
            var runner = new Counting(() => Says("{}"));
            await Styria.Preview.ProjectContext.PrepareAsync(Path.Combine(folder, "Form.axaml"), runner);
            Assert.Equal(0, runner.Runs);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}

public class FormHostFolderTests
{
    [Fact]
    public void The_folder_is_the_users_own_and_the_same_for_the_same_form()
    {
        var own = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var folder = FormHost.FolderFor("C:/x/App.csproj", "App.Main");
        Assert.StartsWith(Path.Combine(own, "Styria", "run"), folder);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "Styria", folder);
        Assert.Equal(folder, FormHost.FolderFor("C:/x/../x/App.csproj", "App.Main"));
        Assert.NotEqual(folder, FormHost.FolderFor("C:/x/App.csproj", "App.Other"));
        Assert.NotEqual(folder, FormHost.FolderFor("C:/y/App.csproj", "App.Main"));
    }
}

public class PackageRecordTests
{
    private static string Project(string? record)
    {
        var folder = Directory.CreateTempSubdirectory("styria-record").FullName;
        if (record is not null)
        {
            Directory.CreateDirectory(Path.Combine(folder, "obj"));
            File.WriteAllText(Path.Combine(folder, "obj", "project.assets.json"), record);
        }

        return folder;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"packageFolders":{},"libraries":{},"targets":{"net11.0":{}}}""")]
    public void A_project_not_restored_or_with_no_packages_is_nothing_to_warn_of(string? record)
    {
        var folder = Project(record);
        try
        {
            Assert.Empty(Styria.Preview.ProjectContext.ReadRecord(folder, out var warning));
            Assert.Null(warning);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"packageFolders":{},"libraries":{},"targets":{}}""")]
    public void A_record_that_cannot_be_read_is_told_not_hidden(string record)
    {
        var folder = Project(record);
        try
        {
            Assert.Empty(Styria.Preview.ProjectContext.ReadRecord(folder, out var warning));
            Assert.Contains("could not be read", warning);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_assemblies_of_a_package_are_found_where_the_record_says()
    {
        var folder = Project(null);
        try
        {
            var packages = Path.Combine(folder, "pkgs");
            Directory.CreateDirectory(Path.Combine(packages, "my.lib", "1.0.0", "lib", "net11.0"));
            File.WriteAllText(Path.Combine(packages, "my.lib", "1.0.0", "lib", "net11.0", "My.Lib.dll"), "");
            Directory.CreateDirectory(Path.Combine(folder, "obj"));
            var record = new System.Text.Json.Nodes.JsonObject
            {
                ["packageFolders"] = new System.Text.Json.Nodes.JsonObject { [packages] = new System.Text.Json.Nodes.JsonObject() },
                ["libraries"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["My.Lib/1.0.0"] = new System.Text.Json.Nodes.JsonObject { ["path"] = "my.lib/1.0.0" },
                },
                ["targets"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["net11.0"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["My.Lib/1.0.0"] = new System.Text.Json.Nodes.JsonObject
                        {
                            ["runtime"] = new System.Text.Json.Nodes.JsonObject
                            {
                                ["lib/net11.0/My.Lib.dll"] = new System.Text.Json.Nodes.JsonObject(),
                            },
                        },
                    },
                },
            };
            File.WriteAllText(Path.Combine(folder, "obj", "project.assets.json"), record.ToJsonString());

            var found = Assert.Single(Styria.Preview.ProjectContext.ReadRecord(folder, out var warning));
            Assert.Null(warning);
            Assert.Equal(("My.Lib", "My.Lib"), (found.Package, found.Assembly));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}

public class ProjectContextThreadTests
{
    [Fact]
    public async Task Asked_from_many_threads_a_project_is_loaded_once()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "samples", "Notes", "MainWindow.axaml"));
        await Styria.Preview.ProjectContext.PrepareAsync(path);

        var found = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Task.Run(() => Styria.Preview.ProjectContext.FindFor(path))));
        Assert.NotNull(found[0]);
        Assert.All(found, c => Assert.Same(found[0], c));
    }
}
