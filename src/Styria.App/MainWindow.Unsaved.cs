using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class asks what to do with unsaved changes before they would be lost.</summary>
public sealed partial class MainWindow
{
    private bool _asking;
    private bool _closing;

    /// <summary>This method asks about unsaved changes before the window closes.</summary>
    /// <param name="e">The event data.</param>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ApplyTyping();
        if (!_closing && Dirty)
        {
            // Closing can't wait for an answer, so it is stopped, and asked for again after one.
            e.Cancel = true;
            _ = CloseWhenAnswered();
        }

        base.OnClosing(e);
    }

    private async Task CloseWhenAnswered()
    {
        if (!await MayDiscard())
            return;
        _closing = true;
        Close();
    }

    /// <summary>This method tells whether it is all right to leave what is open.</summary>
    /// <returns>True if it is all right to leave; otherwise, false.</returns>
    /// <remarks>It is, if nothing is unsaved, or the user has saved it or said to drop it.</remarks>
    private async Task<bool> MayDiscard()
    {
        ApplyTyping();
        if (!Dirty)
            return true;
        if (_asking)
            return false;

        _asking = true;
        try
        {
            switch (await AskAboutUnsaved())
            {
                case Unsaved.Discard:
                    // Dropped on purpose, so not to be offered back.
                    Recovery?.ForgetKept();
                    return true;
                case Unsaved.Save:
                    Save();
                    // A save that didn't happen has said why, and nothing is to be lost.
                    BackUp();
                    return !Dirty;
                default:
                    return false;
            }
        }
        finally
        {
            _asking = false;
        }
    }

    private Task<Unsaved> AskAboutUnsaved()
    {
        var files = new List<string>();
        if (XamlDirty)
            files.Add(Path.GetFileName(_path)!);
        if (CodeDirty)
            files.Add(Path.GetFileName(CodePath));

        // Closing the dialog by its own button gives the first of the choices, which is Cancel.
        return Choose("Unsaved changes", $"Save changes to {string.Join(" and ", files)}?",
            ("_Save", Unsaved.Save, true, false), ("Do_n't save", Unsaved.Discard, false, false),
            ("Cancel", Unsaved.Cancel, false, true));
    }

    /// <summary>This method asks a question over the window, answered by a button.</summary>
    /// <typeparam name="T">The type of the answer.</typeparam>
    /// <param name="title">The title of the question.</param>
    /// <param name="message">The question.</param>
    /// <param name="choices">The buttons, each with its answer.</param>
    /// <returns>The answer of the button that was pressed.</returns>
    /// <remarks>Closing the window gives the first value.</remarks>
    private Task<T> Choose<T>(string title, string message,
        params (string Text, T Value, bool IsDefault, bool IsCancel)[] choices) where T : struct
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var dialog = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 20,
                MinWidth = 320,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                    buttons,
                },
            },
        };

        foreach (var (text, value, isDefault, isCancel) in choices)
        {
            var button = new Button
            {
                Content = text,
                MinWidth = 90,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = isDefault,
                IsCancel = isCancel,
            };
            button.Click += (_, _) => dialog.Close(value);
            buttons.Children.Add(button);
        }

        return dialog.ShowDialog<T>(this);
    }

    private enum Unsaved { Cancel, Save, Discard }
}
