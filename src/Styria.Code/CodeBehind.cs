using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Styria.Code;

/// <summary>A handler to be written: its name and the type of its event arguments.</summary>
public sealed record Handler(string Name, string ArgsNamespace, string ArgsType);

/// <summary>
/// The C# file behind a XAML file. It is only ever added to: a method, and a using if that is
/// missing. Everything already there stays exactly as it was.
/// </summary>
public sealed class CodeBehind
{
    private const int MaxBytes = 4 * 1024 * 1024;

    private readonly bool _hasPreamble;
    private readonly string _className;

    private CodeBehind(string text, bool hasPreamble, string className)
    {
        Text = text;
        _hasPreamble = hasPreamble;
        _className = className;
        _ = Class();
    }

    public string Text { get; private set; }

    /// <param name="bytes">The file's contents, in UTF-8.</param>
    /// <param name="className">The full name the XAML gives in x:Class.</param>
    /// <exception cref="InvalidDataException">The file can't safely be added to.</exception>
    public static CodeBehind FromBytes(byte[] bytes, string className)
    {
        if (bytes.Length > MaxBytes)
            throw new InvalidDataException("The code file is too large.");
        var hasPreamble = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes.AsSpan(hasPreamble ? 3 : 0));
            return new CodeBehind(text, hasPreamble, className);
        }
        catch (DecoderFallbackException e)
        {
            throw new InvalidDataException("The code file is not valid UTF-8.", e);
        }
    }

    /// <summary>The syntax errors in a C# text, with their lines and columns from 1.</summary>
    public static IReadOnlyList<(int Line, int Column, string Message)> SyntaxErrors(string text) =>
        CSharpSyntaxTree.ParseText(text).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .OrderBy(d => d.Location.SourceSpan.Start)
            .Take(50)
            .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line + 1,
                d.Location.GetLineSpan().StartLinePosition.Character + 1,
                d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();

    public byte[] ToBytes() =>
        [.. _hasPreamble ? Encoding.UTF8.Preamble : [], .. new UTF8Encoding(false).GetBytes(Text)];

    /// <summary>Whether the class has a member of this name.</summary>
    public bool Has(string name) => Class().Members.Any(m => NameOf(m) == name);

    /// <summary>The methods that could handle an event.</summary>
    /// <param name="argsTypes">The event's argument type and the types that one is derived from.</param>
    public IReadOnlyList<string> HandlersFor(IReadOnlyCollection<string> argsTypes) =>
        Class().Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.ReturnType.ToString() == "void" && m.ParameterList.Parameters is [var sender, var args]
                && sender.Type?.ToString().TrimEnd('?') is "object" or "System.Object"
                && args.Type?.ToString().TrimEnd('?') is { } type
                && argsTypes.Contains(type[(type.LastIndexOf('.') + 1)..]))
            .Select(m => m.Identifier.ValueText)
            .Distinct()
            .ToList();

    /// <summary>The line a method starts on, from 1.</summary>
    public int? LineOf(string name) =>
        Class().Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == name)
            is { } method
            ? method.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            : null;

    /// <summary>Where a method is in <see cref="Text"/>.</summary>
    public (int Start, int End)? SpanOf(string name) =>
        Class().Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == name)
            is { } method
            ? (method.Span.Start, method.Span.End)
            : null;

    /// <summary>Writes an empty handler at the end of the class.</summary>
    public void Add(Handler handler)
    {
        if (!SyntaxFacts.IsValidIdentifier(handler.Name)
            || SyntaxFacts.GetKeywordKind(handler.Name) != SyntaxKind.None)
            throw new InvalidDataException($"'{handler.Name}' can't be a method's name.");
        if (Has(handler.Name))
            throw new InvalidDataException($"The class already has a member called {handler.Name}.");

        var newline = Text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var target = Class();
        var close = target.CloseBraceToken.SpanStart;
        var indent = IndentOf(target.SpanStart);
        var member = target.Members.Count > 0 ? IndentOf(target.Members[^1].SpanStart) : indent + "    ";
        var unit = member.Length > indent.Length ? member[indent.Length..] : "    ";

        var method = $"{member}private void {handler.Name}(object? sender, {handler.ArgsType} e){newline}"
            + $"{member}{{{newline}{member}{unit}{newline}{member}}}{newline}";
        var lineStart = Text.LastIndexOf('\n', close) + 1;
        var ownLine = Text.AsSpan(lineStart, close - lineStart).IsWhiteSpace();
        var gap = target.Members.Count > 0 ? newline : "";
        Text = ownLine
            ? Text.Insert(lineStart, gap + method)
            : Text.Insert(close, newline + gap + method + indent);

        AddUsing(handler.ArgsNamespace, newline);
    }

    private void AddUsing(string space, string newline)
    {
        var root = CSharpSyntaxTree.ParseText(Text).GetCompilationUnitRoot();
        var usings = root.DescendantNodes().OfType<UsingDirectiveSyntax>().ToList();
        // System is imported implicitly by most projects; EventArgs needs nothing then.
        if (space.Length == 0 || usings.Any(u => u.Alias is null && u.Name?.ToString() == space)
            || Class().Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
                .Any(n => n.Name.ToString() == space || n.Name.ToString().StartsWith(space + ".", StringComparison.Ordinal)))
            return;

        var line = $"using {space};";
        var last = root.Usings.LastOrDefault();
        if (last is not null)
            Text = Text.Insert(last.Span.End, newline + line);
        else
            Text = Text.Insert(root.Members.Count > 0 ? root.Members[0].SpanStart : 0, line + newline + newline);
    }

    private ClassDeclarationSyntax Class()
    {
        var tree = CSharpSyntaxTree.ParseText(Text);
        if (tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("The code file has errors. Fix them first.");

        var found = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault(c =>
            string.Join('.', c.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse()
                .Select(n => n.Name.ToString()).Append(c.Identifier.ValueText)) == _className);
        return found is { CloseBraceToken.IsMissing: false } && found.CloseBraceToken.IsKind(SyntaxKind.CloseBraceToken)
            ? found
            : throw new InvalidDataException($"The class {_className} isn't in the code file.");
    }

    private string IndentOf(int position)
    {
        var start = position == 0 ? 0 : Text.LastIndexOf('\n', position - 1) + 1;
        var end = start;
        while (end < Text.Length && Text[end] is ' ' or '\t')
            end++;
        return Text[start..end];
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
