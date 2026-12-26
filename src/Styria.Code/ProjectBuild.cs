using System.Globalization;
using System.Text.RegularExpressions;

namespace Styria.Code;

/// <summary>This record describes an error the build reported.</summary>
/// <param name="Line">The line, from 1.</param>
/// <param name="Column">The column, from 1.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="File">The path of the file, or null.</param>
/// <remarks>The file is null if the error names no place.</remarks>
public sealed record BuildError(string? File, int Line, int Column, string Message);

/// <summary>This class builds a project as the user would, and reads what it says is wrong.</summary>
public static partial class ProjectBuild
{
    /// <summary>This method builds a project.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <param name="runner">Runs dotnet, or null to run the real one.</param>
    /// <param name="limit">How long to wait for the build, or null for the usual time.</param>
    /// <param name="cancel">Cancels the build.</param>
    /// <returns>No errors if the build succeeded.</returns>
    public static async Task<IReadOnlyList<BuildError>> RunAsync(string projectFile, IDotnetRunner? runner = null,
        TimeSpan? limit = null, CancellationToken cancel = default)
    {
        var project = new FileInfo(Path.GetFullPath(projectFile));
        // No build server is left running afterwards to hold on to files.
        string[] arguments = ["build", project.Name, "-nologo", "-v:q", "-clp:NoSummary", "-nodeReuse:false"];
        var result = await (runner ?? DotnetRunner.Default).RunAsync(project.DirectoryName!, arguments,
            limit ?? TimeSpan.FromMinutes(5), cancel);
        if (result.TimedOut)
            return [new BuildError(null, 0, 0, "The build took too long and was stopped.")];

        var errors = Parse(result.Output);
        if (errors.Count > 0 || result.ExitCode == 0)
            return errors;
        // Say what dotnet said, where the build itself named no error.
        var why = result.Error.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        return [new BuildError(null, 0, 0, why ?? "The build failed. Run dotnet build to see why.")];
    }

    /// <summary>This method finds the errors in a build's output, each once.</summary>
    /// <param name="output">What the build wrote.</param>
    /// <returns>The errors.</returns>
    public static IReadOnlyList<BuildError> Parse(string output)
    {
        var errors = new List<BuildError>();
        foreach (var line in output.Split('\n'))
        {
            var text = line.TrimEnd();
            if (Placed().Match(text) is { Success: true } at)
            {
                errors.Add(new BuildError(at.Groups["file"].Value, int.Parse(at.Groups["line"].Value, CultureInfo.InvariantCulture),
                    int.Parse(at.Groups["column"].Value, CultureInfo.InvariantCulture), at.Groups["message"].Value));
            }
            else if (Unplaced().Match(text) is { Success: true } general)
            {
                errors.Add(new BuildError(null, 0, 0, general.Groups["message"].Value));
            }
        }

        return errors.Distinct().ToList();
    }

    // Avalonia's XAML errors repeat the place in words after the message, which is left off.
    [GeneratedRegex("""^\s*(?<file>.+?)\((?<line>\d+),(?<column>\d+)(?:,\d+,\d+)?\)\s*:\s*(?:\w+ )?error \w+\s*:\s*(?<message>.*?)(?: Line \d+, position \d+\.)?(?:\s*\[[^\]]*\])?$""")]
    private static partial Regex Placed();

    [GeneratedRegex("""^[^(]*?:\s*(?:\w+ )?error \w+\s*:\s*(?<message>.*?)(?:\s*\[[^\]]*\])?$""")]
    private static partial Regex Unplaced();
}
