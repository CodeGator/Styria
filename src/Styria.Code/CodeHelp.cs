using System.Globalization;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Styria.Code;

/// <summary>This record describes a control that a XAML file names.</summary>
/// <param name="Name">The control's name.</param>
/// <param name="Type">The control's full type name.</param>
/// <remarks>It holds the control's name and its full type name.</remarks>
public sealed record NamedControl(string Name, string Type);

/// <summary>This record describes what a XAML file adds to its class when built.</summary>
/// <param name="Name">The class's full name.</param>
/// <param name="Controls">The controls it names.</param>
/// <remarks>That is its named controls.</remarks>
public sealed record XamlClass(string Name, IReadOnlyList<NamedControl> Controls);

/// <summary>This record describes an error in C#.</summary>
/// <param name="Line">The line, from 1.</param>
/// <param name="Column">The column, from 1.</param>
/// <param name="Message">What is wrong.</param>
/// <remarks>It holds the line and column, counting from one.</remarks>
public sealed record CodeError(int Line, int Column, string Message);

/// <summary>This record holds a set of suggestions for the text at the caret.</summary>
/// <param name="Words">The words that could be typed.</param>
/// <param name="Start">Where the replaced text starts.</param>
/// <remarks>They replace the text from the start up to the caret.</remarks>
public sealed record CodeCompletions(int Start, IReadOnlyList<string> Words);

/// <summary>This class reads a project the way the compiler does, to help with its code.</summary>
/// <remarks>
/// It gives suggestions and errors for a file as it is being edited. Loading it runs the project's
/// source generators, so only do that for a project you trust.
/// </remarks>
public sealed class CodeHelp
{
    private readonly Solution _solution;
    private readonly ProjectId _project;
    private readonly Dictionary<string, DocumentId> _documents;
    private readonly ISourceGenerator[] _generators;
    private readonly CSharpParseOptions _parse;
    private readonly string _folder;
    private readonly DateTime _read;

    private CodeHelp(Solution solution, ProjectId project, Dictionary<string, DocumentId> documents,
        ISourceGenerator[] generators, CSharpParseOptions parse, string folder, DateTime read)
    {
        (_solution, _project, _documents, _generators) = (solution, project, documents, generators);
        (_parse, _folder, _read) = (parse, folder, read);
    }

    /// <summary>This method reads a project, to help with its code.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <returns>The project, read.</returns>
    /// <exception cref="InvalidDataException">The project can't be read.</exception>
    public static async Task<CodeHelp> LoadAsync(string projectFile)
    {
        var read = DateTime.UtcNow;
        var file = new FileInfo(Path.GetFullPath(projectFile));
        var framework = "";
        var first = await QueryAsync(file, ["-getProperty:TargetFrameworks"]);
        if (first.Trim() is { Length: > 0 } several)
            framework = several.Split(';', StringSplitOptions.RemoveEmptyEntries)[0];

        List<string> arguments =
        [
            "-t:ResolveAssemblyReferences;GenerateGlobalUsings", "-p:BuildProjectReferences=false",
            "-getItem:ReferencePath,Compile,Analyzer",
            "-getProperty:OutputType,AssemblyName,Nullable,DefineConstants,AllowUnsafeBlocks",
        ];
        if (framework.Length > 0)
            arguments.Add($"-p:TargetFramework={framework}");
        using var json = JsonDocument.Parse(await QueryAsync(file, arguments));
        var properties = json.RootElement.GetProperty("Properties");
        var items = json.RootElement.GetProperty("Items");
        string Property(string name) => properties.GetProperty(name).GetString() ?? "";
        IEnumerable<string> Items(string name) =>
            items.GetProperty(name).EnumerateArray().Select(i => i.GetProperty("FullPath").GetString()!).ToList();

        var parse = new CSharpParseOptions(LanguageVersion.Preview,
            preprocessorSymbols: Property("DefineConstants").Split(';', StringSplitOptions.RemoveEmptyEntries));
        var options = new CSharpCompilationOptions(
            Property("OutputType") is "Exe" or "WinExe" ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
            allowUnsafe: Property("AllowUnsafeBlocks").Equals("true", StringComparison.OrdinalIgnoreCase),
            nullableContextOptions: Property("Nullable").Equals("enable", StringComparison.OrdinalIgnoreCase)
                ? NullableContextOptions.Enable : NullableContextOptions.Disable);

        // Read into memory, so that the files stay free to be rebuilt.
        var references = Items("ReferencePath").Where(File.Exists)
            .Select(path => MetadataReference.CreateFromImage(File.ReadAllBytes(path), filePath: path));

        var workspace = new AdhocWorkspace();
        var project = ProjectId.CreateNewId();
        var solution = workspace.CurrentSolution.AddProject(ProjectInfo.Create(project, VersionStamp.Create(),
            Property("AssemblyName"), Property("AssemblyName"), LanguageNames.CSharp,
            compilationOptions: options, parseOptions: parse, metadataReferences: references));

        var documents = new Dictionary<string, DocumentId>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Items("Compile").Where(File.Exists))
        {
            var id = DocumentId.CreateNewId(project);
            solution = solution.AddDocument(id, Path.GetFileName(path),
                SourceText.From(await File.ReadAllTextAsync(path), Encoding.UTF8), filePath: path);
            documents[Path.GetFullPath(path)] = id;
        }

        var loader = new Loader();
        var generators = Items("Analyzer")
            // Avalonia's name generator needs the XAML as it is being edited; see XamlClass.
            .Where(path => File.Exists(path) && !Path.GetFileName(path).StartsWith("Avalonia.", StringComparison.Ordinal))
            .SelectMany(path => new AnalyzerFileReference(path, loader).GetGenerators(LanguageNames.CSharp))
            .ToArray();

        return new CodeHelp(solution, project, documents, generators, parse, file.DirectoryName!, read);
    }

    /// <summary>This method tells whether the project's files have changed since they were read.</summary>
    /// <param name="except">The path of a file to leave out.</param>
    /// <returns>True if something has changed; otherwise, false.</returns>
    public bool IsStale(string except) =>
        Directory.EnumerateFiles(_folder, "*.cs*", SearchOption.AllDirectories)
            .Where(path => (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                && !path.Equals(except, StringComparison.OrdinalIgnoreCase)
                && !Path.GetRelativePath(_folder, path).Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Any(path => File.GetLastWriteTimeUtc(path) > _read);

    /// <summary>This method finds the compiler's errors in a file, as it would be with this text.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="text">The file's text.</param>
    /// <param name="xaml">What the project's XAML files add to their classes.</param>
    /// <returns>The errors.</returns>
    public Task<IReadOnlyList<CodeError>> ErrorsAsync(string path, string text, IReadOnlyList<XamlClass> xaml) =>
        Task.Run<IReadOnlyList<CodeError>>(async () =>
        {
            var document = await DocumentAsync(path, text, xaml);
            var model = await document.GetSemanticModelAsync();
            return model!.GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .OrderBy(d => d.Location.SourceSpan.Start)
                .Take(50)
                .Select(d => new CodeError(d.Location.GetLineSpan().StartLinePosition.Line + 1,
                    d.Location.GetLineSpan().StartLinePosition.Character + 1,
                    d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)))
                .ToList();
        });

    /// <summary>This method suggests what could be typed at the caret.</summary>
    /// <param name="typed">The character just typed, or null if suggestions were asked for.</param>
    /// <param name="path">The path of the file.</param>
    /// <param name="text">The file's text.</param>
    /// <param name="offset">The caret's position in the text.</param>
    /// <param name="xaml">What the project's XAML files add to their classes.</param>
    /// <returns>The completions, or null if there are none.</returns>
    public Task<CodeCompletions?> CompleteAsync(
        string path, string text, int offset, char? typed, IReadOnlyList<XamlClass> xaml) =>
        Task.Run<CodeCompletions?>(async () =>
        {
            var document = await DocumentAsync(path, text, xaml);
            var service = CompletionService.GetService(document)!;
            // Roslyn triggers on a word's first letter only, but a later one may be what brings the list
            // back, so letters ask the way a key press for suggestions does.
            var trigger = typed is { } c && !char.IsLetter(c) && c != '_'
                ? CompletionTrigger.CreateInsertionTrigger(c) : CompletionTrigger.Invoke;
            if (trigger.Kind == CompletionTriggerKind.Insertion && !service.ShouldTriggerCompletion(await document.GetTextAsync(), offset, trigger))
                return null;
            var list = await service.GetCompletionsAsync(document, offset, trigger: trigger);
            // Where a new name is being made up, nothing should be pressed on the user.
            if (list is null || (typed is not null && list.SuggestionModeItem is not null))
                return null;
            // After these, what is offered writes a whole member, which takes more than a word.
            var before = text.AsSpan(0, list.Span.Start).TrimEnd();
            if (before.EndsWith("override") || before.EndsWith("partial"))
                return null;
            var words = list.ItemsList
                .Where(i => !i.Tags.Contains("Snippet"))
                .OrderBy(i => i.SortText, StringComparer.OrdinalIgnoreCase)
                .Select(i => i.DisplayText)
                .Distinct()
                .ToList();
            return words.Count == 0 ? null : new CodeCompletions(list.Span.Start, words);
        });

    private async Task<Document> DocumentAsync(string path, string text, IReadOnlyList<XamlClass> xaml)
    {
        path = Path.GetFullPath(path);
        var solution = _solution;
        var source = SourceText.From(text, Encoding.UTF8);
        if (_documents.TryGetValue(path, out var id))
        {
            solution = solution.WithDocumentText(id, source);
        }
        else
        {
            id = DocumentId.CreateNewId(_project);
            solution = solution.AddDocument(id, Path.GetFileName(path), source, filePath: path);
        }

        var compilation = await solution.GetProject(_project)!.GetCompilationAsync();
        foreach (var type in xaml)
        {
            var generated = DocumentId.CreateNewId(_project);
            solution = solution.AddDocument(generated, type.Name + ".g.cs",
                SourceText.From(Declare(type, compilation!), Encoding.UTF8));
        }

        if (_generators.Length > 0)
        {
            compilation = await solution.GetProject(_project)!.GetCompilationAsync();
            var run = CSharpGeneratorDriver.Create(_generators, parseOptions: _parse)
                .RunGenerators(compilation!).GetRunResult();
            foreach (var tree in run.GeneratedTrees)
            {
                solution = solution.AddDocument(DocumentId.CreateNewId(_project), Path.GetFileName(tree.FilePath),
                    await tree.GetTextAsync());
            }
        }

        return solution.GetDocument(id)!;
    }

    private static string Declare(XamlClass type, Compilation compilation)
    {
        var dot = type.Name.LastIndexOf('.');
        var declared = compilation.GetTypeByMetadataName(type.Name);
        var text = new StringBuilder("#nullable enable\n");
        if (dot > 0)
            text.Append(CultureInfo.InvariantCulture, $"namespace {type.Name[..dot]};\n");
        text.Append(CultureInfo.InvariantCulture, $"partial class {type.Name[(dot + 1)..]}\n{{\n");
        foreach (var control in type.Controls.DistinctBy(c => c.Name))
        {
            if (SyntaxFacts.IsValidIdentifier(control.Name))
                text.Append(CultureInfo.InvariantCulture, $"    internal global::{control.Type} @{control.Name} = null!;\n");
        }

        if (declared?.GetMembers("InitializeComponent").Length is not > 0)
            text.Append("    public void InitializeComponent(bool loadXaml = true) { }\n");
        return text.Append("}\n").ToString();
    }

    private static async Task<string> QueryAsync(FileInfo project, IEnumerable<string> arguments)
    {
        string[] command = ["msbuild", project.Name, .. arguments];
        var result = await DotnetRunner.Default.RunAsync(project.DirectoryName!, command, TimeSpan.FromSeconds(90));
        if (result.TimedOut)
            throw new InvalidDataException($"Reading {project.Name} took too long.");
        return result.ExitCode == 0
            ? result.Output
            : throw new InvalidDataException($"MSBuild could not read {project.Name}. Has it been built?");
    }

    private sealed class Loader : IAnalyzerAssemblyLoader
    {
        public void AddDependencyLocation(string fullPath)
        {
        }

        public Assembly LoadFromPath(string fullPath) => Assembly.LoadFrom(fullPath);
    }
}
