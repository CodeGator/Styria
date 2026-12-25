using Styria.App;

namespace Styria.Tests;

public class EditableTests
{
    [Fact]
    public void Only_a_c_sharp_file_that_exists_is_handed_to_the_system()
    {
        var folder = Directory.CreateTempSubdirectory("styria-edit").FullName;
        try
        {
            string Make(string name)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, "");
                return path;
            }

            Assert.True(MainWindow.IsEditable(Make("Form.axaml.cs")));
            Assert.True(MainWindow.IsEditable(Make("UPPER.CS")));
            Assert.False(MainWindow.IsEditable(Make("run.bat")));
            Assert.False(MainWindow.IsEditable(Make("tool.exe")));
            Assert.False(MainWindow.IsEditable(Make("Form.cs.lnk")));
            Assert.False(MainWindow.IsEditable(Path.Combine(folder, "Missing.cs")));
            Directory.CreateDirectory(Path.Combine(folder, "Dir.cs"));
            Assert.False(MainWindow.IsEditable(Path.Combine(folder, "Dir.cs")));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
