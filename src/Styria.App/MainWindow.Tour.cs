using Avalonia.Controls;
using Avalonia.Threading;
using Styria.Model;

namespace Styria.App;

/// <summary>This class runs the welcome tour.</summary>
/// <remarks>
/// It starts the tour, opens the example form, and puts everything back when the tour ends. The cards
/// are drawn by <see cref="TourOverlay"/>.
/// </remarks>
public sealed partial class MainWindow
{
    private static int _toursMade;
    private readonly TourOverlay _tour = new();
    private Menu? _menuBar;
    private Control? _toolbar;
    private int? _tourStep;
    private string? _tourFolder;
    private string? _tourReturn;

    /// <summary>This property tells whether the tour starts by itself.</summary>
    /// <remarks>It does so at the start, for someone who has not seen it.</remarks>
    public bool TourAtStart { get; set; }

    /// <summary>This property gets the card being shown, counting from zero.</summary>
    /// <remarks>It is null when there is no tour.</remarks>
    public int? TourCard => _tourStep;

    /// <summary>This method starts the welcome tour, after asking about unsaved changes.</summary>
    /// <returns>A task that ends once the tour has started.</returns>
    /// <remarks>The open form comes back at the end.</remarks>
    public async Task StartTour()
    {
        if (_tourStep is not null || !await MayDiscard())
            return;
        // Seen from now on, even if the program is closed half way.
        Preferences.Default.TourSeen = true;
        try
        {
            Preferences.Default.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(e, "The preferences could not be saved");
        }

        _tourReturn = _path;
        if (_path is not null)
            CloseForm();
        GoToTourCard(0);
    }

    /// <summary>This method does what the user asked of the tour.</summary>
    /// <param name="move">What was asked.</param>
    public void MoveTour(TourMove move)
    {
        if (_tourStep is not { } step)
            return;
        if (move == TourMove.Finish || (move == TourMove.Next && step + 1 >= Tour.Steps.Count))
            EndTour();
        else
            GoToTourCard(move == TourMove.Back ? Math.Max(0, step - 1) : step + 1);
    }

    private void SetUpTour()
    {
        _tour.Where = TourTarget;
        _tour.Asked += (_, move) => MoveTour(move);
        // Decided before the offer of recovered work is, which is made later: a tour is not for someone with work to save.
        Opened += (_, _) =>
        {
            if (TourAtStart && _path is null && _offer is null && !Preferences.Default.TourSeen)
                Dispatcher.UIThread.Post(async () => await StartTour());
        };
        Closed += (_, _) => RemoveTourExample();
    }

    private Control? TourTarget(TourSpot spot) => spot switch
    {
        TourSpot.Menu => _menuBar,
        TourSpot.Toolbar => _toolbar,
        TourSpot.Form => _surface,
        TourSpot.Views => _views,
        TourSpot.None => null,
        _ => _panels?.All.FirstOrDefault(p => p.Id == spot.ToString())?.View,
    };

    private void GoToTourCard(int k)
    {
        var step = Tour.Steps[k];
        if (step.InForm && _path is null)
        {
            if (!OpenTourExample())
            {
                EndTour();
                _status.Text = "The tour could not start.";
                return;
            }
        }
        else if (!step.InForm && _tourFolder is not null)
        {
            // Back to where the tour began; nothing in the example was changed.
            CloseForm();
            RemoveTourExample();
        }

        _tourStep = k;
        // A panel behind a tab is brought to the front.
        if (step.Spot is >= TourSpot.Toolbox and <= TourSpot.Problems && IsPanelShown(step.Spot.ToString()))
            _factory.SetActiveDockable(_panels!.All.First(p => p.Id == step.Spot.ToString()));
        _views.SelectedIndex = 0;
        _tour.Present(step, k + 1, Tour.Steps.Count);
    }

    /// <summary>This method makes the example form in a folder of its own, and opens it.</summary>
    /// <returns>True if it was opened; otherwise, false.</returns>
    private bool OpenTourExample()
    {
        try
        {
            // A folder of its own each time, whichever tours came before.
            var folder = Path.Combine(Path.GetTempPath(), $"styria-tour-{Environment.ProcessId}-{Interlocked.Increment(ref _toursMade)}");
            Directory.CreateDirectory(folder);
            _tourFolder = folder;
            var file = Path.Combine(folder, "Welcome.axaml");
            File.WriteAllText(file, Tour.Example);
            Open(file);
            if (_path is null)
                return false;
            Select(Tour.ExampleButton);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            CrashLog.Write(e, "The tour's example could not be made");
            return false;
        }
    }

    private void EndTour()
    {
        _tour.Dismiss();
        _tourStep = null;
        if (_tourFolder is not null)
        {
            CloseForm();
            RemoveTourExample();
        }

        var back = _tourReturn;
        _tourReturn = null;
        if (back is not null && File.Exists(back))
            Open(back);
        Focus();
    }

    private void RemoveTourExample()
    {
        if (_tourFolder is not { } folder)
            return;
        _tourFolder = null;
        try
        {
            Directory.Delete(folder, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left in the temporary files, which are cleared out in time.
            CrashLog.Write(e, "The tour's example could not be deleted");
        }
    }

    /// <summary>This method closes the open form.</summary>
    /// <remarks>It leaves the window as it is before any form is opened.</remarks>
    private void CloseForm()
    {
        _xamlTimer.Stop();
        _codeTimer.Stop();
        _undo.Clear();
        _redo.Clear();
        _draft = null;
        _typing = false;
        _codeText = null;
        _codeSaved = [];
        ForgetCodeHelp();
        _buildXaml = [];
        _buildCode = [];
        _buildElsewhere = [];
        _known.Clear();
        _ignored.Clear();
        _class = null;
        _project = null;
        _untrusted = null;
        _document = null;
        _preview = null;
        _path = null;
        _saved = [];
        _surface.Content = null;
        _syncing = true;
        _tree.ItemsSource = new List<TreeViewItem>();
        _syncing = false;
        Select(null);
        ShowMissing();
        ShowProjectTools();
        ShowProjectFiles();
        _conflict.IsVisible = false;
        _trust.IsVisible = false;
        ShowXamlError([]);
        _xaml.SetText("", fresh: true);
        _csharp.SetText("", fresh: true);
        _views.SelectedIndex = 0;
        _projectText.Text = "";
        _status.Text = "Open an .axaml file.";
        ShowTitle();
        UpdateButtons();
    }
}
