using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Markup.Xaml;
using Styria.Code;

namespace Styria.Preview;

/// <summary>
/// The built code of the project a XAML file belongs to, so that its own controls, data types
/// and application resources can be used. Loading it runs the project's code.
/// </summary>
public sealed class ProjectContext
{
    private static readonly Dictionary<string, ProjectContext> Loaded = new(StringComparer.OrdinalIgnoreCase);

    private readonly string _directory;
    private readonly DateTime _built;
    private readonly LoadContext _context;
    private readonly string _output;

    private ProjectContext(string directory, string output)
    {
        _directory = directory;
        _output = output;
        _built = File.GetLastWriteTimeUtc(output);
        _context = new LoadContext(output);
        foreach (var (_, name, path) in Recorded())
            _context.Packaged[name] = path;
        Assembly = _context.Load(output);

        var avalonia = Assembly.GetReferencedAssemblies().FirstOrDefault(a => a.Name == "Avalonia.Base")?.Version;
        var ours = typeof(AvaloniaObject).Assembly.GetName().Version!;
        if (avalonia is not null && avalonia.Major != ours.Major)
            throw new InvalidDataException(
                $"The project uses Avalonia {avalonia.Major}; this designer can only draw Avalonia {ours.Major}.");

        // The libraries too, before any XAML of the project's is read: one not yet loaded isn't found.
        _ = OwnAssemblies.ToList();
        _ = PackageAssemblies.ToList();
        ForgetKnownTypes();
    }

    /// <summary>
    /// Avalonia's XAML loader lists the assemblies there are when it first runs, and never looks
    /// again. It has no way to ask it to, so what it keeps is cleared, to be made afresh. A test
    /// with a library loaded late fails if a newer Avalonia keeps it differently.
    /// </summary>
    private static void ForgetKnownTypes()
    {
        var compiler = typeof(AvaloniaRuntimeXamlLoader).Assembly
            .GetType("Avalonia.Markup.Xaml.XamlIl.AvaloniaXamlIlRuntimeCompiler");
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        foreach (var field in compiler?.GetFields(flags).Where(f => f.Name.StartsWith("_sre", StringComparison.Ordinal)
            || f.Name == "_ignoresAccessChecksFromAttribute") ?? [])
        {
            if (!field.IsInitOnly)
                field.SetValue(null, null);
        }
    }

    /// <summary>The project's assembly.</summary>
    public Assembly Assembly { get; }

    /// <summary>The project's assembly, and those of the projects it refers to.</summary>
    internal IEnumerable<Assembly> OwnAssemblies
    {
        get
        {
            yield return Assembly;
            foreach (var name in ReferencedProjects())
            {
                if (TryLoad(name) is { } referenced)
                    yield return referenced;
            }
        }
    }

    /// <summary>The assembly names of the referenced projects, which are usually their file names.</summary>
    /// <returns>The assembly names.</returns>
    private List<string> ReferencedProjects() => References("ProjectReference")
        .Select(path => Path.GetFileNameWithoutExtension(path.Replace('\\', '/')))
        .Where(n => n.Length > 0).Distinct().ToList();

    /// <summary>What the project file itself asks for, of one kind.</summary>
    /// <param name="kind">The kind of item.</param>
    /// <returns>What the items name.</returns>
    private List<string> References(string kind)
    {
        try
        {
            return Directory.GetFiles(_directory, "*.csproj")
                .SelectMany(project => XDocument.Load(project).Descendants())
                .Where(e => e.Name.LocalName == kind)
                .Select(e => e.Attribute("Include")?.Value)
                .OfType<string>().ToList();
        }
        catch (Exception e) when (e is IOException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The assemblies of the packages the project refers to itself, not of what those bring with
    /// them, as the build recorded them.
    /// </summary>
    internal IEnumerable<(string Package, Assembly Assembly)> PackageAssemblies
    {
        get
        {
            var wanted = References("PackageReference").ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Avalonia itself: its controls are in the toolbox already, and the rest are its own parts.
            wanted.Remove("Avalonia");
            wanted.Remove("Avalonia.Desktop");
            foreach (var (package, name, _) in Recorded().Where(r => wanted.Contains(r.Package)))
            {
                if (TryLoad(name) is { } loaded)
                    yield return (package, loaded);
            }
        }
    }

    private Assembly? TryLoad(string name)
    {
        try
        {
            return _context.LoadFromAssemblyName(new AssemblyName(name));
        }
        catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Which assemblies each package gives the project, and where they are, from the record that
    /// restoring it leaves. A library's build doesn't copy them beside its own.
    /// </summary>
    /// <returns>Each package, its assembly and where it is.</returns>
    private List<(string Package, string Assembly, string Path)> Recorded()
    {
        var found = ReadRecord(_directory, out var warning);
        // What could not be read stays told, rather than the packages' controls quietly being missing.
        Warning ??= warning;
        return found;
    }

    /// <summary>Something that went wrong in reading the project, which the user may want to know of.</summary>
    public string? Warning { get; private set; }

    internal static List<(string Package, string Assembly, string Path)> ReadRecord(string directory, out string? warning)
    {
        var found = new List<(string, string, string)>();
        warning = null;
        try
        {
            var record = Path.Combine(directory, "obj", "project.assets.json");
            if (!File.Exists(record))
                return found;
            using var json = JsonDocument.Parse(File.ReadAllText(record));
            var folders = json.RootElement.GetProperty("packageFolders").EnumerateObject().Select(f => f.Name).ToList();
            var libraries = json.RootElement.GetProperty("libraries");
            var target = json.RootElement.GetProperty("targets").EnumerateObject().First(t => !t.Name.Contains('/'));
            foreach (var library in target.Value.EnumerateObject())
            {
                if (!library.Value.TryGetProperty("runtime", out var files)
                    || !libraries.GetProperty(library.Name).TryGetProperty("path", out var within))
                    continue;
                var package = library.Name.Split('/')[0];
                foreach (var file in files.EnumerateObject().Where(f => f.Name.EndsWith(".dll", StringComparison.Ordinal)))
                {
                    var at = folders.Select(f => Path.Combine(f, within.GetString()!, file.Name)).FirstOrDefault(File.Exists);
                    if (at is not null)
                        found.Add((package, Path.GetFileNameWithoutExtension(file.Name), at));
                }
            }
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException
            or UnauthorizedAccessException)
        {
            // What is read before the fault is still of use.
            warning = $"The list of the project's packages could not be read ({e.Message}), so their controls may be missing. Restore the project again.";
        }

        return found;
    }

    /// <summary>Whether the project has been built again since this was loaded from it.</summary>
    public bool Outdated { get; private set; }

    /// <summary>The project file of the nearest folder above a file, or null if there is none.</summary>
    /// <param name="xamlPath">The path of the file.</param>
    /// <returns>The project file, or null.</returns>
    /// <exception cref="InvalidDataException">The folder has more than one project file.</exception>
    private static FileInfo? ProjectOf(string xamlPath)
    {
        for (var folder = new FileInfo(Path.GetFullPath(xamlPath)).Directory; folder is not null; folder = folder.Parent)
        {
            var projects = folder.GetFiles("*.csproj");
            if (projects.Length == 0)
                continue;
            return projects.Length == 1
                ? projects[0]
                : throw new InvalidDataException($"{folder.Name} has more than one project file.");
        }

        return null;
    }

    /// <summary>The project of the nearest folder above a file, or null if there is none.</summary>
    /// <param name="xamlPath">The path of the file.</param>
    /// <returns>The project, or null.</returns>
    /// <remarks>Call <see cref="PrepareAsync"/> first where the caller must not wait on MSBuild.</remarks>
    /// <exception cref="InvalidDataException">The project can't be used as it is.</exception>
    public static ProjectContext? FindFor(string xamlPath) => ProjectOf(xamlPath) is { } project ? Open(project) : null;

    /// <summary>The address the file has inside the built program, for the relative paths in it.</summary>
    /// <param name="xamlPath">The path of the file.</param>
    /// <returns>The address.</returns>
    public Uri AddressOf(string xamlPath)
    {
        var relative = Path.GetRelativePath(_directory, Path.GetFullPath(xamlPath)).Replace('\\', '/');
        return new Uri($"avares://{Assembly.GetName().Name}/{relative}");
    }

    /// <summary>A new copy of the project's application, with its resources and styles.</summary>
    /// <returns>The application, or null if there is none.</returns>
    internal Application? CreateApplication()
    {
        var type = Assembly.GetTypes().FirstOrDefault(t => !t.IsAbstract && t.IsSubclassOf(typeof(Application)));
        if (type is null)
            return null;
        var application = (Application)Activator.CreateInstance(type)!;
        application.Initialize();
        return application;
    }

    private static ProjectContext Open(FileInfo project)
    {
        var output = OutputOf(project);
        if (!File.Exists(output))
            throw new InvalidDataException($"Build {project.Name} first, then open the file again.");

        // One thread at a time, so that a project is never loaded twice into the one process.
        lock (Loaded)
        {
            if (Loaded.TryGetValue(output, out var known))
            {
                // Loaded code can't reliably be swapped for a newer build of itself, so go on with it.
                known.Outdated = known._built != File.GetLastWriteTimeUtc(output);
                return known;
            }

            var context = new ProjectContext(project.DirectoryName!, output);
            Loaded.Add(output, context);
            return context;
        }
    }

    /// <summary>Where each project's assembly goes, as MSBuild said when the project file was as it was then.</summary>
    private static readonly Dictionary<string, (DateTime Written, string Output)> Outputs = new(StringComparer.OrdinalIgnoreCase);

    private static string? KnownOutput(FileInfo project)
    {
        lock (Outputs)
        {
            return Outputs.TryGetValue(project.FullName, out var known) && known.Written == project.LastWriteTimeUtc
                ? known.Output
                : null;
        }
    }

    /// <summary>
    /// Asks MSBuild, without holding anything up, where the assembly of the project a file belongs
    /// to will be, so that opening the file then has no need to wait for it.
    /// </summary>
    /// <param name="xamlPath">The path of the form.</param>
    /// <param name="runner">Runs dotnet, or null to run the real one.</param>
    /// <param name="cancel">Cancels the question.</param>
    /// <exception cref="InvalidDataException">The project can't be read.</exception>
    public static async Task PrepareAsync(string xamlPath, IDotnetRunner? runner = null, CancellationToken cancel = default)
    {
        if (ProjectOf(xamlPath) is { } project)
            await OutputOfAsync(project, runner, cancel);
    }

    /// <summary>Where the project's assembly goes; only if not already told by <see cref="PrepareAsync"/> is it waited for.</summary>
    /// <param name="project">The project file.</param>
    /// <returns>The path of the assembly.</returns>
    private static string OutputOf(FileInfo project) =>
        KnownOutput(project) ?? Task.Run(() => OutputOfAsync(project, null, default)).GetAwaiter().GetResult();

    private static async Task<string> OutputOfAsync(FileInfo project, IDotnetRunner? runner, CancellationToken cancel)
    {
        if (KnownOutput(project) is { } known)
            return known;
        var values = await PropertiesAsync(project, "", runner, cancel);
        var frameworks = values.GetProperty("TargetFrameworks").GetString()!;
        if (frameworks.Length > 0)
            values = await PropertiesAsync(project, frameworks.Split(';', StringSplitOptions.RemoveEmptyEntries)[0], runner, cancel);
        var output = values.GetProperty("TargetPath").GetString()!;
        lock (Outputs)
            Outputs[project.FullName] = (project.LastWriteTimeUtc, output);
        return output;
    }

    private static async Task<JsonElement> PropertiesAsync(FileInfo project, string framework, IDotnetRunner? runner,
        CancellationToken cancel)
    {
        List<string> arguments = ["msbuild", project.Name, "-getProperty:TargetPath,TargetFrameworks"];
        if (framework.Length > 0)
            arguments.Add($"-property:TargetFramework={framework}");

        var result = await (runner ?? DotnetRunner.Default).RunAsync(project.DirectoryName!, arguments,
            TimeSpan.FromSeconds(30), cancel);
        if (result.TimedOut)
            throw new InvalidDataException($"Reading {project.Name} took too long.");
        if (result.ExitCode != 0)
            throw new InvalidDataException($"MSBuild could not read {project.Name}.");
        try
        {
            using var json = JsonDocument.Parse(result.Output);
            return json.RootElement.GetProperty("Properties").Clone();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"MSBuild could not read {project.Name}.", e);
        }
    }

    /// <summary>
    /// Loads the project's assemblies from memory, so the files stay free to be rebuilt. What
    /// the designer has itself (Avalonia above all) is shared, so that the types match.
    /// </summary>
    private sealed class LoadContext(string output) : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver = new(output);
        private readonly string _folder = Path.GetDirectoryName(output)!;

        /// <summary>Where the packages' assemblies are, for those not beside the project's.</summary>
        public Dictionary<string, string> Packaged { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Assembly Load(string path) => LoadFromStream(new MemoryStream(File.ReadAllBytes(path)));

        protected override Assembly? Load(AssemblyName name)
        {
            try
            {
                return Default.LoadFromAssemblyName(name);
            }
            catch (FileNotFoundException)
            {
                var path = _resolver.ResolveAssemblyToPath(name) ?? Path.Combine(_folder, name.Name + ".dll");
                if (!File.Exists(path) && Packaged.TryGetValue(name.Name ?? "", out var packaged))
                    path = packaged;
                return File.Exists(path) ? Load(path) : null;
            }
        }
    }
}
