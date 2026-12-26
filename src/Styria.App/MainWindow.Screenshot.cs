using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Styria.App;

// Taking a picture of the window, for the README and the user guide: --screenshot (Program.cs).
public sealed partial class MainWindow
{
    /// <summary>This method saves a picture of the window as it looks with one view showing.</summary>
    /// <param name="file">The path of the PNG file to write.</param>
    /// <param name="view">The view to show: design, preview, xaml or code.</param>
    /// <param name="select">The name of the kind of element to select, such as Badge, or null for none.</param>
    /// <returns>A task that ends once the picture is saved.</returns>
    /// <remarks>It waits a moment first, for the preview and the panels to draw.</remarks>
    public async Task SaveScreenshot(string file, string view, string? select)
    {
        _views.SelectedIndex = view.ToUpperInvariant() switch
        {
            "PREVIEW" => 1,
            "XAML" => 2,
            "CODE" => 3,
            _ => 0,
        };
        if (select is not null && _document?.Elements.FirstOrDefault(e => e.LocalName == select) is { } element)
            Select(element.Id);
        // Not the folder it happens to be in on this computer.
        if (_path is not null)
            _status.Text = Trying ? "Trying the form." : Path.GetFileName(_path);
        await Task.Delay(1500);
        Dispatcher.UIThread.RunJobs();

        var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
        using var picture = new RenderTargetBitmap(size, new Vector(96, 96));
        picture.Render(this);
        picture.Save(file, new PngBitmapEncoderOptions());
    }
}
