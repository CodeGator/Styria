using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Styria.Code;

/// <summary>This class makes the text of a new form, or of a copy of one under another name.</summary>
public static class NewForm
{
    /// <summary>This method works out the full class name a form at a path would have.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <param name="xamlPath">The path of the form.</param>
    /// <returns>The full class name.</returns>
    /// <exception cref="InvalidDataException">The file's name can't name a class.</exception>
    public static async Task<string> ClassNameForAsync(string projectFile, string xamlPath)
    {
        var name = Path.GetFileNameWithoutExtension(xamlPath);
        if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
            throw new InvalidDataException($"\"{name}\" can't be a class name. Use letters and digits, starting with a letter.");

        var root = (await FormHost.QueryAsync(projectFile, "-getProperty:RootNamespace")).Trim();
        var folders = Path.GetRelativePath(Path.GetDirectoryName(Path.GetFullPath(projectFile))!,
            Path.GetDirectoryName(Path.GetFullPath(xamlPath))!);
        var parts = folders == "." ? [] : folders.Split(Path.DirectorySeparatorChar);
        return string.Join('.', parts.Select(Identifier).Prepend(root).Append(name).Where(p => p.Length > 0));
    }

    /// <summary>This method makes the XAML of a new form.</summary>
    /// <param name="className">The full name of its class, or null for XAML with no code.</param>
    /// <param name="window">True for a window; false for a user control.</param>
    /// <returns>The XAML.</returns>
    public static string Xaml(bool window, string? className)
    {
        var root = window ? "Window" : "UserControl";
        var named = className is null ? ""
            : $"\n        xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"\n        x:Class=\"{className}\"";
        var title = window ? $"\n        Title=\"{className?[(className.LastIndexOf('.') + 1)..] ?? "Window"}\"" : "";
        return ($"<{root} xmlns=\"https://github.com/avaloniaui\"{named}\n        Width=\"400\" Height=\"300\"{title}>\n"
            + $"  <StackPanel Margin=\"16\" Spacing=\"8\">\n  </StackPanel>\n</{root}>\n").ReplaceLineEndings();
    }

    /// <summary>This method makes the code-behind of a new form.</summary>
    /// <param name="window">True for a window; false for a user control.</param>
    /// <param name="className">The full name of the class.</param>
    /// <returns>The code.</returns>
    public static string CodeBehind(bool window, string className)
    {
        var dot = className.LastIndexOf('.');
        var space = dot < 0 ? "" : $"namespace {className[..dot]};\n\n";
        var name = className[(dot + 1)..];
        var kind = window ? "Window" : "UserControl";
        return ($"using Avalonia.Controls;\n\n{space}public partial class {name} : {kind}\n{{\n"
            + $"    public {name}() => InitializeComponent();\n}}\n").ReplaceLineEndings();
    }

    /// <summary>This method changes the class that a XAML text names.</summary>
    /// <param name="xaml">The XAML.</param>
    /// <param name="from">The class named now.</param>
    /// <param name="to">The class to name.</param>
    /// <returns>The changed XAML.</returns>
    public static string RenameXaml(string xaml, string from, string to) =>
        Regex.Replace(xaml, $"""(:Class\s*=\s*["']){Regex.Escape(from)}(?=["'])""", m => m.Groups[1].Value + to);

    /// <summary>This method renames the class in a code-behind file.</summary>
    /// <param name="code">The code-behind text.</param>
    /// <param name="from">The class's full name now.</param>
    /// <param name="to">The class's new full name.</param>
    /// <returns>The changed code.</returns>
    /// <remarks>
    /// If the class moves to another namespace, the old one is still used, so that what was beside it
    /// is still found.
    /// </remarks>
    public static string RenameCode(string code, string from, string to)
    {
        var (oldSpace, oldName) = Split(from);
        var (newSpace, newName) = Split(to);
        var root = CSharpSyntaxTree.ParseText(code).GetCompilationUnitRoot();

        var names = root.DescendantTokens()
            .Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == oldName);
        root = root.ReplaceTokens(names, (t, _) => SyntaxFactory.Identifier(t.LeadingTrivia, newName, t.TrailingTrivia));

        if (oldSpace != newSpace && newSpace.Length > 0
            && root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault() is { } declared)
        {
            root = root.ReplaceNode(declared.Name, SyntaxFactory.ParseName(newSpace).WithTriviaFrom(declared.Name));
            var text = root.ToFullString();
            return oldSpace.Length == 0 ? text : $"using {oldSpace};{Environment.NewLine}{text}";
        }

        return root.ToFullString();
    }

    private static string Identifier(string folder)
    {
        var clean = Regex.Replace(folder, @"\W", "_");
        return clean.Length > 0 && char.IsDigit(clean[0]) ? "_" + clean : clean;
    }

    private static (string Space, string Name) Split(string className)
    {
        var dot = className.LastIndexOf('.');
        return dot < 0 ? ("", className) : (className[..dot], className[(dot + 1)..]);
    }
}
