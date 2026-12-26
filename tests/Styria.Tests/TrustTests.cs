using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Styria.App;

namespace Styria.Tests;

/// <summary>The tests open the sample projects without being asked; the ones below use stores of their own.</summary>
internal static class TrustEverything
{
    private sealed class Store() : TrustStore(null)
    {
        private readonly HashSet<string> _untrusted = new(StringComparer.OrdinalIgnoreCase);

        public void Distrust(string folder) => _untrusted.Add(Normal(folder));

        private static string Normal(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        public override bool IsTrusted(string folder) => !_untrusted.Contains(Normal(folder)) || base.IsTrusted(folder);
    }

    private static readonly Store Everything = new();

    [ModuleInitializer]
    internal static void Start() => TrustStore.Default = Everything;

    /// <summary>Takes a folder out of what is trusted, until it is trusted by the window; no other test looks at it.</summary>
    /// <param name="folder">The path of the folder.</param>
    internal static void Distrust(string folder) => Everything.Distrust(folder);
}

public class TrustTests
{
    private static string Temporary()
    {
        var folder = Directory.CreateTempSubdirectory("styria-trust").FullName;
        return folder;
    }

    [Fact]
    public void Nothing_is_trusted_until_it_is_said_to_be_and_that_is_remembered()
    {
        var folder = Temporary();
        try
        {
            var file = Path.Combine(folder, "state", "trusted.json");
            var project = Path.Combine(folder, "App");
            var store = new TrustStore(file);
            Assert.False(store.IsTrusted(project));

            store.Trust(project);
            Assert.True(store.IsTrusted(project + Path.DirectorySeparatorChar));
            Assert.True(new TrustStore(file).IsTrusted(project));
            Assert.False(new TrustStore(file).IsTrusted(Path.Combine(folder, "Other")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"a\":1}")]
    public void A_list_that_cannot_be_read_trusts_nothing(string text)
    {
        var folder = Temporary();
        try
        {
            var file = Path.Combine(folder, "trusted.json");
            File.WriteAllText(file, text);
            Assert.False(new TrustStore(file).IsTrusted(folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public Task An_untrusted_project_is_drawn_without_its_code_until_it_is_trusted() => PreviewTests.Session.Dispatch(async () =>
    {
        var folder = Temporary();
        try
        {
            File.WriteAllText(Path.Combine(folder, "App.csproj"), "<Project />");
            var xaml = Path.Combine(folder, "Form.axaml");
            File.WriteAllText(xaml, "<Window xmlns=\"https://github.com/avaloniaui\" />");
            TrustEverything.Distrust(folder);

            var window = new MainWindow(xaml) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.NeedsTrust);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "No project");

            await window.TrustFolder();
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.NeedsTrust);
            Assert.True(TrustStore.Default.IsTrusted(folder));
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }, CancellationToken.None);
}
