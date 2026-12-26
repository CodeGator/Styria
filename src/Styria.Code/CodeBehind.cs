using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Styria.Code;

/// <summary>This record describes a handler to be written.</summary>
/// <param name="Name">The handler's name.</param>
/// <param name="ArgsNamespace">The namespace of the event arguments' type.</param>
/// <param name="ArgsType">The name of the event arguments' type.</param>
/// <remarks>It holds the handler's name and the type of its event arguments.</remarks>
public sealed record Handler(string Name, string ArgsNamespace, string ArgsType);

/// <summary>This class is the C# file behind a XAML file.</summary>
/// <remarks>
/// It is only ever added to: a method, and a using if that is missing. Everything already there stays
/// exactly as it was.
/// </remarks>
public sealed class CodeBehind
{
    private const int MaxBytes = 4 * 1024 * 1024;

    private readonly bool _hasPreamble;
    private readonly string _className;

    /// <summary>This property gets the text of the code file, as it now is.</summary>
    public string Text { get; private set; }

    private CodeBehind(string text, bool hasPreamble, string className)
    {
        Text = text;
        _hasPreamble = hasPreamble;
        _className = className;
        _ = Class();
    }

    /// <summary>This method reads a code-behind file.</summary>
    /// <param name="bytes">The file's contents, in UTF-8.</param>
    /// <param name="className">The full name the XAML gives in x:Class.</param>
    /// <returns>The code that was read.</returns>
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

    /// <summary>This method finds the syntax errors in a C# text.</summary>
    /// <param name="text">The C# text.</param>
    /// <returns>The errors, with their lines and columns from 1.</returns>
    /// <remarks>It gives their lines and columns, counting from one.</remarks>
    public static IReadOnlyList<(int Line, int Column, string Message)> SyntaxErrors(string text) =>
        CSharpSyntaxTree.ParseText(text).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .OrderBy(d => d.Location.SourceSpan.Start)
            .Take(50)
            .Select(d => (d.Location.GetLineSpan().StartLinePosition.Line + 1,
                d.Location.GetLineSpan().StartLinePosition.Character + 1,
                d.GetMessage(System.Globalization.CultureInfo.InvariantCulture)))
            .ToList();

    /// <summary>This method gives the file's bytes, in UTF-8.</summary>
    /// <returns>The bytes to save.</returns>
    public byte[] ToBytes() =>
        [.. _hasPreamble ? Encoding.UTF8.Preamble : [], .. new UTF8Encoding(false).GetBytes(Text)];

    /// <summary>This method tells whether the class has a member of this name.</summary>
    /// <param name="name">The member's name.</param>
    /// <returns>True if there is such a member; otherwise, false.</returns>
    public bool Has(string name) => Class().Members.Any(m => NameOf(m) == name);

    /// <summary>This method lists the methods that could handle an event.</summary>
    /// <param name="argsTypes">The event's argument type and the types that one is derived from.</param>
    /// <returns>The names of the methods.</returns>
    public IReadOnlyList<string> HandlersFor(IReadOnlyCollection<string> argsTypes) =>
        Class().Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.ReturnType.ToString() == "void" && m.ParameterList.Parameters is [var sender, var args]
                && sender.Type?.ToString().TrimEnd('?') is "object" or "System.Object"
                && args.Type?.ToString().TrimEnd('?') is { } type
                && argsTypes.Contains(type[(type.LastIndexOf('.') + 1)..]))
            .Select(m => m.Identifier.ValueText)
            .Distinct()
            .ToList();

    /// <summary>This method finds the line a method starts on, counting from one.</summary>
    /// <param name="name">The method's name.</param>
    /// <returns>The line, or null if there is no such method.</returns>
    public int? LineOf(string name) =>
        Class().Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == name)
            is { } method
            ? method.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            : null;

    /// <summary>This method finds where a method is in the text.</summary>
    /// <param name="name">The method's name.</param>
    /// <returns>The start and end of the method, or null if there is no such method.</returns>
    public (int Start, int End)? SpanOf(string name) =>
        Class().Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == name)
            is { } method
            ? (method.Span.Start, method.Span.End)
            : null;

    /// <summary>This method writes an empty handler at the end of the class.</summary>
    /// <param name="handler">The handler to write.</param>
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
