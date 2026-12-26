using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Styria.Code;

/// <summary>This class writes a small app that opens one form of a project.</summary>
/// <remarks>
/// The app is written to a temporary folder, and uses the form's real class and handlers. Where an app
/// of the solution uses the project, its Application is started too, for its styles and whatever it
/// sets up.
/// </remarks>
public static class FormHost
{
    private static readonly string[] AvaloniaPackages = ["Avalonia", "Avalonia.Desktop", "Avalonia.Themes.Fluent"];

    // Where it is made is the user's own: in a shared temporary folder another user could have made it
    // first, with a project of theirs in it, to be built and run as this one.
    private const UnixFileMode PrivateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>This method writes an app to show a form in.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <param name="className">The form's full class name.</param>
    /// <param name="avaloniaVersion">The version of Avalonia to use.</param>
    /// <returns>The project file of the app that was written.</returns>
    /// <exception cref="InvalidDataException">The project can't be read.</exception>
    public static async Task<string> CreateAsync(string projectFile, string className, string avaloniaVersion)
    {
        var project = Path.GetFullPath(projectFile);
        var (framework, assembly, version) = await ReadAsync(project);
        var app = FindApplication(project, assembly);

        var folder = CreatePrivate(FolderFor(project, className));
        version = version.Length > 0 && char.IsDigit(version[0]) ? version : avaloniaVersion;

        var references = new[] { project, app?.Project }.OfType<string>().Distinct()
            .Select(path => new XElement("ProjectReference", new XAttribute("Include", path)));
        var host = new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"),
            new XElement("PropertyGroup",
                new XElement("OutputType", "WinExe"),
                new XElement("TargetFramework", framework),
                new XElement("Nullable", "disable"),
                new XElement("ImplicitUsings", "disable")),
            new XElement("ItemGroup",
                AvaloniaPackages.Select(name =>
                    new XElement("PackageReference", new XAttribute("Include", name), new XAttribute("Version", version))),
                references));

        var file = Path.Combine(folder, "FormHost.csproj");
        await File.WriteAllTextAsync(file, host.ToString());
        await File.WriteAllTextAsync(Path.Combine(folder, "Program.cs"), Program(assembly, className, app));
        return file;
    }

    /// <summary>This method works out the folder the app for a form is written to.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <param name="className">The form's full class name.</param>
    /// <returns>The path of the folder.</returns>
    /// <remarks>It is the same for the same form, and the user's alone.</remarks>
    public static string FolderFor(string projectFile, string className)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(projectFile) + "|" + className)))[..12];
        var own = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(own.Length > 0 ? own : Path.GetTempPath(), "Styria", "run", key);
    }

    internal static async Task<string> QueryAsync(string project, params string[] arguments)
    {
        string[] command = ["msbuild", Path.GetFileName(project), .. arguments];
        var result = await DotnetRunner.Default.RunAsync(Path.GetDirectoryName(project)!, command, DotnetRunner.Query);
        return result.Succeeded
            ? result.Output
            : throw new InvalidDataException(result.TimedOut
                ? $"Reading {Path.GetFileName(project)} took too long."
                : $"MSBuild could not read {Path.GetFileName(project)}.");
    }

    private static string CreatePrivate(string path) => (OperatingSystem.IsWindows()
        ? Directory.CreateDirectory(path)
        : Directory.CreateDirectory(path, PrivateMode)).FullName;

    private static string Program(string assembly, string className, Borrowed? app)
    {
        static string Literal(string value) => SyntaxFactory.Literal(value).Text;
        var configure = app is null
            ? "AppBuilder.Configure<PlainApp>()"
            : $"AppBuilder.Configure(() => (Application)Create({Literal(app.Assembly)}, {Literal(app.Class)}))";
        return $$"""
            using System;
            using System.Reflection;
            using Avalonia;
            using Avalonia.Controls;
            using Avalonia.Controls.ApplicationLifetimes;
            using Avalonia.Themes.Fluent;

            internal class PlainApp : Application
            {
                public override void Initialize() => Styles.Add(new FluentTheme());
            }

            internal static class Program
            {
                [STAThread]
                public static int Main(string[] args)
                {
                    try
                    {
                        var lifetime = new ClassicDesktopStyleApplicationLifetime { Args = args };
                        {{configure}}.UsePlatformDetect().SetupWithLifetime(lifetime);
                        var form = Create({{Literal(assembly)}}, {{Literal(className)}});
                        // In place of whatever window the app's own startup made.
                        lifetime.MainWindow = form as Window ?? Around((Control)form);
                        return lifetime.Start(args);
                    }
                    catch (Exception e)
                    {
                        while (e is TargetInvocationException && e.InnerException != null)
                            e = e.InnerException;
                        Console.Error.WriteLine("Failed: " + e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" "));
                        return 1;
                    }
                }

                private static object Create(string assembly, string type) =>
                    Activator.CreateInstance(Assembly.Load(assembly).GetType(type, true), true);

                private static Window Around(Control control)
                {
                    var window = new Window { Content = control, Title = control.GetType().Name, Width = 800, Height = 600 };
                    if (!double.IsNaN(control.Width) && !double.IsNaN(control.Height))
                        window.SizeToContent = SizeToContent.WidthAndHeight;
                    return window;
                }
            }
            """;
    }

    private static async Task<(string Framework, string Assembly, string Avalonia)> ReadAsync(string project)
    {
        var first = await QueryAsync(project, "-getProperty:TargetFrameworks");
        var framework = first.Trim().Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        List<string> arguments = ["-getProperty:TargetFramework,AssemblyName", "-getItem:PackageReference"];
        if (framework is not null)
            arguments.Add($"-p:TargetFramework={framework}");

        using var json = JsonDocument.Parse(await QueryAsync(project, [.. arguments]));
        var properties = json.RootElement.GetProperty("Properties");
        framework = properties.GetProperty("TargetFramework").GetString()!;
        // A library for any .NET can't be run by itself; this one can run it.
        if (framework.StartsWith("netstandard", StringComparison.Ordinal))
            framework = "net11.0";
        var version = json.RootElement.GetProperty("Items").GetProperty("PackageReference").EnumerateArray()
            .Where(i => i.GetProperty("Identity").GetString() == "Avalonia" && i.TryGetProperty("Version", out _))
            .Select(i => i.GetProperty("Version").GetString())
            .FirstOrDefault() ?? "";
        return (framework, properties.GetProperty("AssemblyName").GetString()!, version);
    }

    /// <summary>This method finds the project's own Application.</summary>
    /// <param name="project">The path of the project file.</param>
    /// <param name="assembly">The path of the project's assembly.</param>
    /// <returns>The application found, or null if there is none.</returns>
    /// <remarks>If it has none, it finds that of a project of the solution that uses it.</remarks>
    private static Borrowed? FindApplication(string project, string assembly)
    {
        if (ApplicationIn(project) is { } own)
            return new Borrowed(project, assembly, own);

        var root = new FileInfo(project).Directory!;
        for (var folder = root; folder is not null; folder = folder.Parent)
        {
            if (folder.EnumerateFiles("*.sln*").Any())
            {
                root = folder;
                break;
            }
        }

        // With no solution, the folder beside the project's own is as far as it is fair to look.
        if (root.FullName == Path.GetDirectoryName(project) && root.Parent is not null)
            root = root.Parent;

        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
        foreach (var other in root.EnumerateFiles("*.csproj", options).Take(200).OrderBy(f => f.FullName, StringComparer.Ordinal))
        {
            if (References(other.FullName, project) && ApplicationIn(other.FullName) is { } found)
                return new Borrowed(other.FullName, Path.GetFileNameWithoutExtension(other.Name), found);
        }

        return null;
    }

    private static bool References(string from, string to)
    {
        try
        {
            return XDocument.Load(from).Descendants()
                .Where(e => e.Name.LocalName == "ProjectReference")
                .Select(e => e.Attribute("Include")?.Value)
                .OfType<string>()
                .Any(path => Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar), Path.GetDirectoryName(from)!)
                    .Equals(to, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>This method finds the class in a project's folder that derives from Application.</summary>
    /// <param name="project">The path of the project file.</param>
    /// <returns>The full name of the class, or null if there is none.</returns>
    private static string? ApplicationIn(string project)
    {
        var folder = Path.GetDirectoryName(project)!;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var path in Directory.EnumerateFiles(folder, "*.cs", options)
            .Where(p => !Path.GetRelativePath(folder, p).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Take(2000))
        {
            var text = File.ReadAllText(path);
            if (!text.Contains("Application", StringComparison.Ordinal))
                continue;
            var found = CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
                .FirstOrDefault(c => c.BaseList?.Types.Any(t => t.Type.ToString() is "Application" or "Avalonia.Application") == true);
            if (found is not null)
            {
                return string.Join('.', found.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
                    .Select(n => n.Name.ToString()).Append(found.Identifier.ValueText));
            }
        }

        return null;
    }

    private sealed record Borrowed(string Project, string Assembly, string Class);
}
