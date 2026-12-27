namespace Styria.Code;

/// <summary>This class says where Styria keeps the user's files: <c>CodeGator\Styria</c> in an application data folder.</summary>
public static class DataFolder
{
    /// <summary>This property gets Styria's folder in the roaming application data.</summary>
    public static string Roaming => Under(Environment.SpecialFolder.ApplicationData);

    /// <summary>This property gets Styria's folder in the local application data.</summary>
    public static string Local => Under(Environment.SpecialFolder.LocalApplicationData);

    // The temp folder, if Windows names no application data folder.
    private static string Under(Environment.SpecialFolder kind)
    {
        var root = Environment.GetFolderPath(kind);
        return Path.Combine(root.Length > 0 ? root : Path.GetTempPath(), "CodeGator", "Styria");
    }
}
