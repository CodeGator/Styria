using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Styria.Code;

/// <summary>This record describes a method of the class behind a XAML file.</summary>
/// <param name="ArgsType">The simple name of its event arguments, if it is shaped like a handler.</param>
/// <param name="Shape">Its parameters and body without its name: the same before and after a rename.</param>
/// <param name="File">The file it is in.</param>
/// <param name="Name">The method's name.</param>
public sealed record Method(string Name, string? ArgsType, string Shape, string File);

/// <summary>This class holds everything the class behind a XAML file is made of.</summary>
/// <remarks>
/// That is its parts in every file of the project, and the classes of the project it derives from. It
/// is only read, to see what exists.
/// </remarks>
public sealed class ClassCode
{
    private const int MaxFiles = 5000;
    private const long MaxBytes = 4 * 1024 * 1024;

    /// <summary>This property lists the names of all members, inherited ones included.</summary>
    public IReadOnlySet<string> Members { get; }

    /// <summary>This property lists the methods the class itself declares.</summary>
    public IReadOnlyList<Method> Methods { get; }

    private ClassCode(HashSet<string> members, List<Method> methods)
    {
        Members = members;
        Methods = methods;
    }

    /// <summary>This method lists the methods that could handle an event.</summary>
    /// <param name="argsTypes">The types of the event arguments that are accepted.</param>
    /// <returns>The names of the methods.</returns>
    public IReadOnlyList<string> HandlersFor(IReadOnlyCollection<string> argsTypes) =>
        Methods.Where(m => m.ArgsType is not null && argsTypes.Contains(m.ArgsType)).Select(m => m.Name).Distinct().ToList();

    /// <summary>This method reads the class behind a XAML file.</summary>
    /// <param name="edited">The code file as it is being edited, if not as it is on disk.</param>
    /// <param name="codeBehindPath">The path of the code-behind file.</param>
    /// <param name="className">The class's full name.</param>
    /// <returns>
    /// Null when nothing can be said for certain: there is no code file, it has errors, or the
    /// class isn't in it.
    /// </returns>
    public static ClassCode? Read(string codeBehindPath, string className, string? edited = null)
    {
        if ((edited ?? ReadText(codeBehindPath)) is not { } main)
            return null;
        var tree = CSharpSyntaxTree.ParseText(main);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error)
            || !Classes(tree).Any(c => FullName(c) == className))
            return null;

        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Sources(codeBehindPath))
        {
            if (ReadText(path) is { } text)
                sources[path] = text;
        }

        sources[Path.GetFullPath(codeBehindPath)] = main;

        var members = new HashSet<string>(StringComparer.Ordinal);
        var methods = new List<Method>();
        var bases = new Queue<string>();
        var seen = new HashSet<string>();

        void Take(string simpleName, Func<ClassDeclarationSyntax, bool> matches, bool own)
        {
            foreach (var (path, text) in sources)
            {
                if (!text.Contains(simpleName, StringComparison.Ordinal))
                    continue;
                foreach (var found in Classes(CSharpSyntaxTree.ParseText(text)).Where(matches))
                {
                    foreach (var member in found.Members)
                    {
                        if (NameOf(member) is { } name)
                            members.Add(name);
                        if (own && member is MethodDeclarationSyntax method)
                            methods.Add(Describe(method, path));
                    }

                    foreach (var parent in found.BaseList?.Types ?? [])
                        bases.Enqueue(SimpleName(parent.Type));
                }
            }
        }

        var simple = className[(className.LastIndexOf('.') + 1)..];
        seen.Add(simple);
        Take(simple, c => FullName(c) == className, true);
        while (bases.TryDequeue(out var next))
        {
            if (seen.Add(next))
                Take(next, c => c.Identifier.ValueText == next, false);
        }

        return new ClassCode(members, methods);
    }

    /// <summary>This method finds the C# files of the code file's project, or else of its folder.</summary>
    /// <param name="codeBehindPath">The path of the code-behind file.</param>
    /// <returns>The paths of the C# files.</returns>
    private static IEnumerable<string> Sources(string codeBehindPath)
    {
        var own = Path.GetDirectoryName(Path.GetFullPath(codeBehindPath))!;
        var project = new DirectoryInfo(own);
        while (project is not null && !project.EnumerateFiles("*.csproj").Any())
            project = project.Parent;

        var root = project?.FullName ?? own;
        var options = new EnumerationOptions { RecurseSubdirectories = project is not null, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(root, "*.cs", options)
            .Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"))
            .Take(MaxFiles);
    }

    private static string? ReadText(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length <= MaxBytes ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IEnumerable<ClassDeclarationSyntax> Classes(SyntaxTree tree) =>
        tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>();

    private static string FullName(ClassDeclarationSyntax found) =>
        string.Join('.', found.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
            .Select(n => n.Name.ToString()).Append(found.Identifier.ValueText));

    private static string SimpleName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax q => SimpleName(q.Right),
        AliasQualifiedNameSyntax a => SimpleName(a.Name),
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => type.ToString(),
    };

    private static Method Describe(MethodDeclarationSyntax method, string path)
    {
        var name = method.Identifier.ValueText;
        string? args = null;
        if (method.ReturnType.ToString() == "void" && method.ParameterList.Parameters is [var sender, var second]
            && sender.Type?.ToString().TrimEnd('?') is "object" or "System.Object"
            && second.Type?.ToString().TrimEnd('?') is { } type)
            args = type[(type.LastIndexOf('.') + 1)..];

        // Tokens only, so that reformatting changes nothing; a call to itself is renamed too.
        var body = (SyntaxNode?)method.Body ?? method.ExpressionBody?.Expression;
        var shape = string.Join(' ', method.ParameterList.DescendantTokens()
            .Concat(body?.DescendantTokens() ?? [])
            .Select(t => t.Text == name ? "~" : t.Text));
        return new Method(name, args, method.ReturnType + " " + shape, path);
    }

    private static string? NameOf(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax m => m.Identifier.ValueText,
        PropertyDeclarationSyntax p => p.Identifier.ValueText,
        FieldDeclarationSyntax f => f.Declaration.Variables[0].Identifier.ValueText,
        EventDeclarationSyntax e => e.Identifier.ValueText,
        BaseTypeDeclarationSyntax t => t.Identifier.ValueText,
        _ => null,
    };
}
