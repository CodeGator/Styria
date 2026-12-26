using System.Text;
using Styria.App;
using Styria.Code;
using Styria.Model;
using Styria.Preview;
using Styria.PropertyGrid;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace Styria.Tests;

internal static class Sample
{
    public static byte[] Bytes { get; } = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "sign-in.axaml"));

    public static XamlDocument Load() => XamlDocument.FromBytes(Bytes);

    public static XamlElement Button(this XamlDocument document, string content) =>
        document.Elements.Single(e => e.Attributes.Any(a => a.Name == "Content" && a.Value == content));
}

public class DocumentTests
{
    [Theory]
    [InlineData("\n", false)]
    [InlineData("\r\n", false)]
    [InlineData("\r\n", true)]
    public void Saving_unchanged_gives_the_same_bytes(string newline, bool bom)
    {
        var text = Encoding.UTF8.GetString(Sample.Bytes).Replace("\r\n", "\n").Replace("\n", newline);
        byte[] bytes = [.. bom ? Encoding.UTF8.GetPreamble() : [], .. Encoding.UTF8.GetBytes(text)];

        Assert.Equal(bytes, XamlDocument.FromBytes(bytes).ToBytes());
    }

    [Fact]
    public void Saving_utf16_gives_the_same_bytes()
    {
        byte[] bytes = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<a b='é' />")];

        Assert.Equal(bytes, XamlDocument.FromBytes(bytes).ToBytes());
    }

    [Fact]
    public void Changing_a_value_changes_only_that_text()
    {
        var document = Sample.Load();
        var before = document.Text;

        document.SetAttribute(document.Button("Cancel").Id, "Content", "Close");

        Assert.Equal(before.Replace("Content=\"Cancel\"", "Content=\"Close\""), document.Text);
    }

    [Fact]
    public void Values_are_escaped_for_the_quote_in_use()
    {
        var document = Sample.Load();
        var id = document.Button("Remember me").Id;
        const string value = "a < b & \"c\" 'd'\nnext";

        document.SetAttribute(id, "Content", value);

        Assert.Contains("Content='a &lt; b &amp; \"c\" &apos;d&apos;&#xA;next'", document.Text);
        Assert.Equal(value, document.Elements[id].Attributes.Single(a => a.Name == "Content").Value);
    }

    [Fact]
    public void A_new_attribute_goes_after_the_last()
    {
        var document = Sample.Load();
        var before = document.Text;

        document.SetAttribute(document.Button("Cancel").Id, "IsEnabled", "False");

        Assert.Equal(before.Replace("Click=\"OnCancel\"", "Click=\"OnCancel\" IsEnabled=\"False\""), document.Text);
    }

    [Theory]
    [InlineData("<a>")]
    [InlineData("<a b='1' b='2'/>")]
    [InlineData("<!DOCTYPE a [<!ENTITY e SYSTEM 'file:///c:/windows/win.ini'>]><a>&e;</a>")]
    [InlineData("")]
    public void Unsound_files_are_refused(string text) =>
        Assert.Throws<InvalidDataException>(() => XamlDocument.FromBytes(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Deep_nesting_is_refused()
    {
        var text = string.Concat(Enumerable.Repeat("<a>", 10_000)) + string.Concat(Enumerable.Repeat("</a>", 10_000));

        Assert.Throws<InvalidDataException>(() => XamlDocument.FromBytes(Encoding.UTF8.GetBytes(text)));
    }

    [Fact]
    public void A_refused_edit_changes_nothing()
    {
        var document = Sample.Load();
        var before = document.Text;

        Assert.Throws<InvalidDataException>(() => document.SetAttribute(0, "nope:Name", "x"));
        Assert.Throws<InvalidDataException>(() => document.SetAttribute(0, "two words", "x"));
        Assert.Equal(before, document.Text);
    }
}

public class EditTests
{
    [Theory]
    [InlineData("<a>\n  <b />\n</a>", "<a>\n  <b />\n  <new />\n</a>")]
    [InlineData("<a>\r\n\t<b />\r\n</a>", "<a>\r\n\t<b />\r\n\t<new />\r\n</a>")]
    [InlineData("<a />", "<a>\n  <new />\n</a>")]
    [InlineData("<a></a>", "<a>\n  <new />\n</a>")]
    [InlineData("<a><b/></a>", "<a><b/>\n  <new />\n</a>")]
    public void Inserting_adds_an_indented_line(string before, string after)
    {
        var document = Read(before);

        var id = document.Insert(0, "<new />");

        Assert.Equal(after, document.Text);
        Assert.Equal("new", document.Elements[id].Name);
    }

    [Fact]
    public void Inserting_after_a_child_follows_it()
    {
        var document = Read("<a>\n  <b />\n  <c />\n</a>");

        document.Insert(0, "<new />", 1);

        Assert.Equal("<a>\n  <b />\n  <new />\n  <c />\n</a>", document.Text);
    }

    [Theory]
    [InlineData("<a>\n  <b />\n  <c>\n    <d />\n  </c >\n</a>", 2, "<a>\n  <b />\n</a>")]
    [InlineData("<a>\r\n  <b />  \r\n  <c />\r\n</a>", 1, "<a>\r\n  <c />\r\n</a>")]
    [InlineData("<a><b x='>'/><c>t</c></a>", 1, "<a><c>t</c></a>")]
    public void Deleting_takes_the_element_and_its_lines(string before, int id, string after)
    {
        var document = Read(before);

        document.Delete(id);

        Assert.Equal(after, document.Text);
    }

    [Fact]
    public void Adding_then_deleting_gives_the_file_back()
    {
        var document = Sample.Load();
        var panel = document.Elements.First(e => e.LocalName == "StackPanel").Id;

        document.Delete(document.Insert(panel, "<Button />"));

        Assert.Equal(Sample.Bytes, document.ToBytes());
    }

    [Fact]
    public void The_root_cannot_be_deleted() =>
        Assert.Throws<InvalidOperationException>(() => Sample.Load().Delete(0));

    private static XamlDocument Read(string text) => XamlDocument.FromBytes(Encoding.UTF8.GetBytes(text));
}

public class MoveTests
{
    [Theory]
    [InlineData(1, 0, 1, "<a>\n  <c />\n  <b />\n  <d />\n</a>")]
    [InlineData(3, 0, 0, "<a>\n  <d />\n  <b />\n  <c />\n</a>")]
    [InlineData(1, 0, 2, "<a>\n  <c />\n  <d />\n  <b />\n</a>")]
    public void Moving_reorders_lines(int element, int parent, int index, string after)
    {
        var document = Read("<a>\n  <b />\n  <c />\n  <d />\n</a>");

        var id = document.Move(element, parent, index);

        Assert.Equal(after, document.Text);
        Assert.Equal(index + 1, id);
    }

    [Fact]
    public void Moving_to_the_same_place_changes_nothing()
    {
        var text = "<a>\n  <!-- x -->\n  <b />\n  <c />\n</a>";
        var document = Read(text);

        document.Move(2, 0, 1);

        Assert.Equal(text, document.Text);
    }

    [Fact]
    public void Moving_into_a_panel_reindents_but_leaves_values_alone()
    {
        var document = Read("<a>\r\n  <p>\r\n  </p>\r\n  <b t='1\r\n  2'>\r\n    <c />\r\n  </b>\r\n</a>");

        document.Move(2, 1, 0);

        Assert.Equal(
            "<a>\r\n  <p>\r\n    <b t='1\r\n  2'>\r\n      <c />\r\n    </b>\r\n  </p>\r\n</a>",
            document.Text);
    }

    [Fact]
    public void A_comment_stays_with_what_it_was_above()
    {
        var document = Read("<a>\n  <!-- about b -->\n  <b />\n  <c />\n</a>");

        document.Move(2, 0, 0);

        Assert.Equal("<a>\n  <c />\n  <!-- about b -->\n  <b />\n</a>", document.Text);
    }

    [Fact]
    public void An_element_cannot_go_inside_itself()
    {
        var document = Read("<a><b><c/></b></a>");

        Assert.Throws<InvalidOperationException>(() => document.Move(1, 2, 0));
        Assert.Throws<InvalidOperationException>(() => document.Move(0, 1, 0));
    }

    private static XamlDocument Read(string text) => XamlDocument.FromBytes(Encoding.UTF8.GetBytes(text));
}

public class ResetTests
{
    [Theory]
    [InlineData("<a b='1' c='2'/>", "b", "<a c='2'/>")]
    [InlineData("<a b='1'\n   c='2' />", "c", "<a b='1' />")]
    public void Removing_an_attribute_takes_its_space(string before, string name, string after)
    {
        var document = XamlDocument.FromBytes(Encoding.UTF8.GetBytes(before));

        document.RemoveAttribute(0, name);

        Assert.Equal(after, document.Text);
    }
}

public class CodeBehindTests
{
    private static readonly Handler Click = new("Save_Click", "Avalonia.Interactivity", "RoutedEventArgs");

    [Fact]
    public void A_handler_is_added_at_the_end_with_its_using()
    {
        var code = Read("using System;\r\n\r\nnamespace A;\r\n\r\npublic partial class W\r\n{\r\n    // keep  me\r\n    public W() { }\r\n}\r\n");

        code.Add(Click);

        Assert.Equal(
            "using System;\r\nusing Avalonia.Interactivity;\r\n\r\nnamespace A;\r\n\r\npublic partial class W\r\n{\r\n    // keep  me\r\n    public W() { }\r\n\r\n"
            + "    private void Save_Click(object? sender, RoutedEventArgs e)\r\n    {\r\n        \r\n    }\r\n}\r\n",
            code.Text);
        Assert.Equal(["Save_Click"], code.HandlersFor(["RoutedEventArgs", "EventArgs"]));
        Assert.Equal(11, code.LineOf("Save_Click"));
    }

    [Fact]
    public void Only_methods_that_fit_are_offered()
    {
        var code = Read("namespace A { class W { void One(object s, System.EventArgs e) { } int Two(object s, System.EventArgs e) => 0; void Three() { } } }");

        Assert.Equal(["One"], code.HandlersFor(["RoutedEventArgs", "EventArgs"]));
    }

    [Theory]
    [InlineData("namespace A; class Other { }")]
    [InlineData("namespace A; class W {")]
    public void A_file_that_cannot_be_added_to_is_refused(string text) =>
        Assert.Throws<InvalidDataException>(() => Read(text));

    [Fact]
    public void A_name_in_use_or_no_name_is_refused()
    {
        var code = Read("namespace A; class W { int Save_Click; }");

        Assert.Throws<InvalidDataException>(() => code.Add(Click));
        Assert.Throws<InvalidDataException>(() => code.Add(Click with { Name = "class" }));
        Assert.Throws<InvalidDataException>(() => code.Add(Click with { Name = "a b" }));
    }

    private static CodeBehind Read(string text) => CodeBehind.FromBytes(Encoding.UTF8.GetBytes(text), "A.W");
}

public class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new Dock.Avalonia.Themes.Fluent.DockFluentTheme());
        Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://Styria.Tests/"))
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml"),
        });
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public class PreviewTests
{
    private static readonly string[] LayoutPanels = ["Toolbox", "Project", "Tree", "Events"];
    private static readonly string[] GuidePanels = ["Toolbox", "Project", "Tree", "Properties", "Events", "Problems"];

    internal static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(TestApp));

    private const string Page = "<StackPanel xmlns='https://github.com/avaloniaui' "
        + "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>\n  <Grid>\n    |\n  </Grid>\n</StackPanel>";

    private const string Places = """
        <Canvas xmlns="https://github.com/avaloniaui" Width="400" Height="300">
          <Button Canvas.Left="20" Canvas.Top="30" Width="80" Height="30" />
          <Button Canvas.Right="10" Canvas.Bottom="10" Width="80" Height="30" />
          <Grid Canvas.Left="0" Canvas.Top="100" Width="200" Height="100" ColumnDefinitions="100,100" RowDefinitions="50,50">
            <Button Margin="4" />
          </Grid>
          <Border Canvas.Left="220" Canvas.Top="100" Width="100" Height="100">
            <Button HorizontalAlignment="Left" VerticalAlignment="Top" />
          </Border>
          <StackPanel Canvas.Left="220" Canvas.Top="220" Width="100">
            <Button Content="One" />
          </StackPanel>
        </Canvas>
        """;

    [Fact]
    public Task Every_palette_control_can_be_added_and_drawn() => Session.Dispatch(() =>
    {
        foreach (var item in XamlPreview.Palette)
        {
            var document = Sample.Load();
            var (parent, after) = XamlPreview.PlaceFor(document, null)!.Value;

            var id = document.Insert(parent, item.Xaml, after);

            Assert.NotNull(XamlPreview.Load(document).ControlFor(id));
        }
    }, CancellationToken.None);

    [Fact]
    public Task A_new_control_goes_in_a_panel_or_after_the_selection() => Session.Dispatch(() =>
    {
        var document = Sample.Load();
        var outer = document.Elements.First(e => e.LocalName == "StackPanel").Id;
        var button = document.Button("Cancel");

        Assert.Equal((outer, null), XamlPreview.PlaceFor(document, outer));
        Assert.Equal((button.ParentId!.Value, button.Id), XamlPreview.PlaceFor(document, button.Id));
        // The window already has its one child, so this goes in the first panel.
        Assert.Equal((outer, null), XamlPreview.PlaceFor(document, 0));
    }, CancellationToken.None);

    [Fact]
    public Task A_window_is_drawn_with_its_projects_code_and_resources() => Session.Dispatch(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "samples", "Notes", "MainWindow.axaml");
        var document = XamlDocument.FromBytes(File.ReadAllBytes(path));
        var project = ProjectContext.FindFor(path);
        Assert.NotNull(project);

        // Twice, as every edit loads again.
        for (var i = 0; i < 2; i++)
        {
            var preview = XamlPreview.Load(document, project, path);
            var window = new Window { Content = preview.Root };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var badge = preview.ControlFor(document.Elements.Single(e => e.LocalName == "Badge").Id);
            Assert.Equal("Notes.Badge", badge?.GetType().FullName);
            var title = (TextBlock)preview.ControlFor(document.Elements.Single(e => e.LocalName == "TextBlock").Id)!;
            Assert.Equal(24, title.FontSize);
            var button = (Button)preview.ControlFor(document.Elements.Single(e => e.LocalName == "Button").Id)!;
            Assert.Equal(Color.Parse("#7B3FBF"), Assert.IsAssignableFrom<ISolidColorBrush>(button.Background).Color);
            window.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task A_tree_row_takes_drops_before_into_and_after() => Session.Dispatch(() =>
    {
        var document = Sample.Load();
        var cancel = document.Button("Cancel");
        var row = cancel.ParentId!.Value;
        var outer = document.Elements[row].ParentId!.Value;
        var check = document.Elements.Single(e => e.LocalName == "CheckBox").Id;

        // A control takes nothing inside it, so its two halves are before and after.
        Assert.Equal((outer, 3, TreeZone.Before), XamlPreview.TreeDrop(document, check, 0.4));
        Assert.Equal((outer, 4, TreeZone.After), XamlPreview.TreeDrop(document, check, 0.6));
        // A panel also takes drops inside; under its open row is its first place.
        Assert.Equal((row, 2, TreeZone.Into), XamlPreview.TreeDrop(document, row, 0.5));
        Assert.Equal((outer, 4, TreeZone.Before), XamlPreview.TreeDrop(document, row, 0.1));
        Assert.Equal((row, 0, TreeZone.After), XamlPreview.TreeDrop(document, row, 0.9));
        // The dragged element isn't counted, and takes nothing into itself.
        Assert.Equal((row, 1, TreeZone.After), XamlPreview.TreeDrop(document, document.Button("Sign in").Id, 0.9, cancel.Id));
        Assert.Null(XamlPreview.TreeDrop(document, cancel.Id, 0.5, row));
    }, CancellationToken.None);

    [Fact]
    public Task The_tree_keeps_controls_out_of_properties() => Session.Dispatch(() =>
    {
        var document = Sample.Load();
        var styles = document.Elements.Single(e => e.LocalName == "Window.Styles").Id;

        Assert.Null(XamlPreview.TreeDrop(document, styles, 0.1));
        Assert.Null(XamlPreview.TreeDrop(document, 0, 0.5));
    }, CancellationToken.None);

    [Fact]
    public Task A_controls_properties_are_listed_with_fitting_editors() => OnScreen((document, preview) =>
    {
        var button = preview.PropertiesOf(document, document.Button("Cancel").Id).ToDictionary(p => p.Name);

        Assert.Equal(PropertyEditor.TrueFalse, button["IsEnabled"].Editor);
        Assert.Equal(PropertyEditor.Color, button["Background"].Editor);
        Assert.Equal(PropertyEditor.Choice, button["HorizontalAlignment"].Editor);
        Assert.Contains("Center", button["HorizontalAlignment"].Choices);
        Assert.Equal("True", button["IsEnabled"].Current);
        Assert.Contains("Margin", button.Keys);
        Assert.Contains("Classes", button.Keys);
        Assert.DoesNotContain("Grid.Row", button.Keys);
        Assert.DoesNotContain("Template", button.Keys);
    });

    [Fact]
    public Task A_grid_and_its_children_offer_rows_and_columns() => Session.Dispatch(() =>
    {
        var document = XamlDocument.FromBytes(Encoding.UTF8.GetBytes(
            "<Grid xmlns='https://github.com/avaloniaui'><Button/></Grid>"));
        var preview = XamlPreview.Load(document);

        var grid = preview.PropertiesOf(document, 0).ToDictionary(p => p.Name);
        var child = preview.PropertiesOf(document, 1).ToDictionary(p => p.Name);

        Assert.Equal(PropertyEditor.Definitions, grid["RowDefinitions"].Editor);
        Assert.Equal(PropertyEditor.Definitions, grid["ColumnDefinitions"].Editor);
        Assert.Equal("In the Grid", child["Grid.Row"].Group);
        Assert.Equal("0", child["Grid.Column"].Current);
        Assert.DoesNotContain("Visual.FlowDirection", child.Keys);
        Assert.Equal("0,0,0,0", child["Margin"].Current);
    }, CancellationToken.None);

    [Fact]
    public Task Every_listed_choice_and_flag_can_be_loaded() => Session.Dispatch(() =>
    {
        var original = Sample.Load();
        var id = original.Button("Cancel").Id;
        var properties = XamlPreview.Load(original).PropertiesOf(original, id);
        foreach (var property in properties.Where(p => p.Editor is PropertyEditor.Choice or PropertyEditor.TrueFalse))
        {
            var document = Sample.Load();
            document.SetAttribute(id, property.Name,
                property.Editor == PropertyEditor.TrueFalse ? "True" : property.Choices[0]);

            var error = Record.Exception(() => XamlPreview.Load(document));

            Assert.True(error is null, $"{property.Name}: {error?.Message}");
        }
    }, CancellationToken.None);

    [Fact]
    public Task Properties_come_with_avalonias_descriptions() => OnScreen((document, preview) =>
    {
        var button = preview.PropertiesOf(document, document.Button("Cancel").Id).ToDictionary(p => p.Name);

        Assert.Contains("margin", button["Margin"].Description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("enabled", button["IsEnabled"].Description, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Thickness", button["Margin"].TypeName);
    });

    [Fact]
    public Task The_grid_marks_set_values_and_folds_categories() => Session.Dispatch(() =>
    {
        var grid = new PropertyGridView();
        var window = new Window { Content = grid, Width = 360, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        grid.Show("Button", 1,
        [
            new GridProperty("Content", "Common", GridEditor.Text, [], "Go", null),
            new GridProperty("Width", "Layout", GridEditor.Text, [], null, "Auto"),
        ]);
        Dispatcher.UIThread.RunJobs();

        TextBlock? Label(string text) =>
            grid.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Text == text);
        Assert.Equal(FontWeight.Bold, Label("Content")!.FontWeight);
        Assert.Equal(FontWeight.Normal, Label("Width")!.FontWeight);

        var set = new List<string>();
        grid.ValueSet += (name, value) => set.Add($"{name}={value}");
        var box = grid.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "Width");
        box.Text = "90";
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Width=90"], set);

        grid.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "▾ Layout")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Label("Width"));
        Assert.NotNull(Label("Content"));
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_controls_events_are_listed_with_their_argument_types() => Session.Dispatch(() =>
    {
        var document = Sample.Load();

        var events = XamlPreview.EventsOf(document, document.Button("Cancel").Id).ToDictionary(e => e.Name);

        Assert.Equal("RoutedEventArgs", events["Click"].ArgsType);
        Assert.Equal("Avalonia.Interactivity", events["Click"].ArgsNamespace);
        Assert.NotNull(events["Click"].Description);
    }, CancellationToken.None);

    [Fact]
    public Task The_preview_can_be_used_resized_and_keeps_what_was_typed() => Session.Dispatch(() =>
    {
        var document = Sample.Load();
        var pane = new PreviewPane();
        var told = new List<string>();
        pane.Told += told.Add;
        var window = new Window { Content = pane, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        pane.Show(document, null, null);
        Dispatcher.UIThread.RunJobs();
        T First<T>() => pane.GetVisualDescendants().OfType<T>().First();
        Button Named(string content) =>
            pane.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == content);

        Named("Sign in").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(["Click: OnSignIn (not run in the preview)."], told);

        var name = pane.GetVisualDescendants().OfType<TextBox>().First(b => b.PlaceholderText == "User name");
        name.Text = "typed";
        pane.Show(document, null, null);
        Assert.Equal("typed", name.Text);

        var surface = (Control)First<CheckBox>().GetVisualAncestors().OfType<Border>()
            .First(b => b.Width is 360);
        pane.SelectSize(1);
        Assert.Equal((390d, 844d), (surface.Width, surface.Height));
        pane.SelectTheme(2);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeVariant.Dark, name.ActualThemeVariant);
        // The page behind the controls turns dark too.
        var page = surface.GetVisualAncestors().OfType<Border>().First(b => b.Background is ISolidColorBrush);
        var color = ((ISolidColorBrush)page.Background!).Color;
        Assert.True(color.R < 80 && color.G < 80 && color.B < 80, $"The page is {color}.");
        pane.SelectSize(0);
        Assert.Equal((360d, 300d), (surface.Width, surface.Height));
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_projects_window_turns_dark_in_a_dark_preview() => Session.Dispatch(() =>
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "samples", "Notes", "MainWindow.axaml"));
        var pane = new PreviewPane();
        var window = new Window { Content = pane, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        pane.Show(XamlDocument.FromBytes(File.ReadAllBytes(path)), ProjectContext.FindFor(path), path);
        pane.SelectTheme(2);
        Dispatcher.UIThread.RunJobs();

        var title = pane.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "My notes");
        var behind = title.GetVisualAncestors().OfType<Border>().First(b => b.Background is ISolidColorBrush);
        Assert.Equal(Colors.Black, ((ISolidColorBrush)behind.Background!).Color);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task Outside_changes_are_never_overwritten_unasked() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var path = Path.Combine(folder.FullName, "a.axaml");
            const string Xaml = "<StackPanel xmlns='https://github.com/avaloniaui'><Button Content='One'/></StackPanel>";
            File.WriteAllText(path, Xaml);
            var window = new MainWindow(path);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("a.axaml - Styria", window.Title);

            // Nothing unsaved: an outside change is simply taken in.
            File.WriteAllText(path, Xaml.Replace("One", "Two"));
            window.CheckDisk();
            window.Change(1, "Width", "90");
            Assert.StartsWith("●", window.Title);

            // Unsaved work: saving must not replace what someone else wrote.
            var theirs = Xaml.Replace("One", "Three");
            File.WriteAllText(path, theirs);
            window.Save();
            Assert.Equal(theirs, File.ReadAllText(path));

            window.KeepMine();
            window.Save();
            Assert.Contains("Content='Two' Width=\"90\"", File.ReadAllText(path));
            Assert.Equal("a.axaml - Styria", window.Title);

            window.Change(1, "Width", "95");
            File.WriteAllText(path, theirs);
            window.Reload();
            Assert.Equal("a.axaml - Styria", window.Title);
            window.Undo();
            window.Save();
            Assert.Contains("Width=\"95\"", File.ReadAllText(path));
            window.Close();
        }
        finally
        {
            folder.Delete(true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task The_editor_keeps_line_endings_and_lights_up_a_stretch_of_text() => Session.Dispatch(() =>
    {
        var editor = new CodeEditor("XML", 2);
        const string Text = "<a>\r\n  <b c='1' />\r\n  <d/>\r\n</a>";
        var edits = 0;
        editor.Edited += () => edits++;
        editor.SetText(Text, fresh: true);
        var start = Text.IndexOf("<d", StringComparison.Ordinal);
        editor.Highlight(start, start + 4);

        Assert.Equal("<d/>", editor.Highlighted);
        editor.SetText(Text.Replace("'1'", "'22'"));
        Assert.Equal(Text.Replace("'1'", "'22'"), editor.Text);
        Assert.Equal(0, edits);
        editor.Type("'22'", "'3'");
        Assert.Equal(1, edits);
    }, CancellationToken.None);

    [Fact]
    public Task The_xaml_tab_shows_the_selected_element() => Session.Dispatch(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sign-in.axaml");
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>()
            .First(t => t.ItemCount == 4);
        window.Select(Sample.Load().Button("Cancel").Id);

        tabs.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();

        var pane = window.GetVisualDescendants().OfType<CodeEditor>().First(p => p.IsVisible);
        Assert.True(pane.IsVisible);
        Assert.Equal("<Button Content=\"Cancel\"  Click=\"OnCancel\"/>", pane.Highlighted);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_code_tab_shows_handlers_before_and_after_they_are_saved() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var path = Path.Combine(folder.FullName, "a.axaml");
            File.WriteAllText(path, "<StackPanel xmlns='https://github.com/avaloniaui' "
                + "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' x:Class='A.View'><Button Name='Go'/></StackPanel>");
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var tab = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStripItem>()
                .Single(t => t.Content as string == "Code");
            Assert.False(tab.IsVisible);

            File.WriteAllText(path + ".cs", "namespace A;\n\npublic partial class View\n{\n}\n");
            window.CheckCode();
            Assert.True(tab.IsVisible);

            window.Activate(1, "Click");
            Dispatcher.UIThread.RunJobs();
            var editor = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);
            Assert.StartsWith("private void Go_Click", editor.Highlighted);
            Assert.StartsWith("●", window.Title);
            Assert.DoesNotContain("Go_Click", File.ReadAllText(path + ".cs"));

            // What is typed in the handler is what gets saved.
            editor.Type("e)\n    {\n        ", "e)\n    {\n        Close();");
            window.Save();
            Assert.Equal("a.axaml - Styria", window.Title);
            Assert.Contains("Close();", File.ReadAllText(path + ".cs"));

            // A mistake is marked on its line, and can still be saved.
            editor.Type("Close();", "Close()");
            window.ApplyTyping();
            Assert.Contains("Close()", editor.Text.Split('\n')[Assert.Single(editor.Errors).Line - 1]);
            window.Save();
            Assert.Contains("Close()\n", File.ReadAllText(path + ".cs"));
            editor.Type("Close()", "Close();");
            window.ApplyTyping();
            Assert.Empty(editor.Errors);

            // Unsaved typing is not replaced by an outside change.
            File.WriteAllText(path + ".cs", "namespace A;\n\npublic partial class View\n{\n}\n");
            window.CheckDisk();
            Assert.Contains("Close();", editor.Text);
            window.Save();
            Assert.DoesNotContain("Close();", File.ReadAllText(path + ".cs"));
            window.Reload();
            window.CheckCode();
            Assert.DoesNotContain("Close();", editor.Text);

            File.Delete(path + ".cs");
            window.CheckCode();
            Assert.False(tab.IsVisible);
            Assert.False(editor.IsEffectivelyVisible);
            window.Close();
        }
        finally
        {
            folder.Delete(true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task A_renamed_or_missing_handler_is_noticed_and_can_be_fixed() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var path = Path.Combine(folder.FullName, "a.axaml");
            File.WriteAllText(path, "<StackPanel xmlns='https://github.com/avaloniaui' "
                + "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' x:Class='A.View'>"
                + "<Button Click='OnSave'/><Button Click='OnSave'/><Button Click='Elsewhere'/><Button Click='Inherited'/></StackPanel>");
            const string Code = "namespace A;\n\npublic partial class View : Base\n{\n"
                + "    private void OnSave(object? sender, RoutedEventArgs e)\n    {\n        Save();\n    }\n}\n";
            File.WriteAllText(path + ".cs", Code);
            File.WriteAllText(Path.Combine(folder.FullName, "More.cs"),
                "namespace A;\npublic partial class View { void Elsewhere(object? s, RoutedEventArgs e) { } }\n"
                + "public class Base { protected void Inherited(object? s, RoutedEventArgs e) { } }\n");
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            List<string> Buttons() => window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible).Select(b => b.Content as string ?? "").ToList();
            void Press(string content)
            {
                window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == content)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
            }

            Dispatcher.UIThread.RunJobs();
            // Methods in other files of the class, and inherited ones, are not missing.
            Assert.DoesNotContain("Ignore", Buttons());

            // Renamed and reformatted: recognised, and every event follows in one step.
            File.WriteAllText(path + ".cs", Code.Replace("OnSave", "OnSaveClicked").Replace("        Save();", "Save();"));
            window.CheckCode();
            Dispatcher.UIThread.RunJobs();
            Press("Use OnSaveClicked");
            window.Save();
            Assert.Equal(2, File.ReadAllText(path).Split("Click='OnSaveClicked'").Length - 1);
            Assert.DoesNotContain("Ignore", Buttons());

            // Renamed and rewritten: no guess, but it can be created again.
            File.WriteAllText(path + ".cs", Code.Replace("OnSave", "Other").Replace("Save();", "Close();"));
            window.CheckCode();
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(Buttons(), b => b.StartsWith("Use ", StringComparison.Ordinal));
            Press("Create OnSaveClicked");
            Assert.StartsWith("●", window.Title);
            window.Save();
            Assert.Contains("void OnSaveClicked(", File.ReadAllText(path + ".cs"));
            Assert.DoesNotContain("Ignore", Buttons());

            // Removing takes it off the XAML, and undo puts it back and warns again.
            File.WriteAllText(path + ".cs", Code.Replace("OnSave", "Gone"));
            window.CheckCode();
            Dispatcher.UIThread.RunJobs();
            Press("Remove from XAML");
            Assert.DoesNotContain("Ignore", Buttons());
            window.Undo();
            Dispatcher.UIThread.RunJobs();
            Press("Ignore");
            Assert.DoesNotContain("Ignore", Buttons());
            window.Close();
        }
        finally
        {
            folder.Delete(true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task Typed_xaml_updates_the_design_and_mistakes_are_marked() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var path = Path.Combine(folder.FullName, "a.axaml");
            const string Xaml = "<StackPanel xmlns='https://github.com/avaloniaui'>\r\n  <Button Content='One'/>\r\n</StackPanel>";
            File.WriteAllText(path, Xaml);
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>()
                .First(t => t.ItemCount == 4);
            tabs.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            var editor = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);
            List<string?> Drawn()
            {
                tabs.SelectedIndex = 0;
                Dispatcher.UIThread.RunJobs();
                var found = window.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Content is "One" or "Two" or "Three")
                    .Select(b => b.Content as string).ToList();
                tabs.SelectedIndex = 2;
                Dispatcher.UIThread.RunJobs();
                return found;
            }

            editor.Type("'One'", "'Two'");
            Assert.Equal(["Two"], Drawn());
            window.Undo();
            Assert.Contains("'One'", editor.Text);

            // Broken: marked on its line, the design stays, and nothing else may overwrite the typing.
            editor.Type("<Button Content='One'/>", "<Button Content='Three'>");
            window.ApplyTyping();
            Assert.Equal(3, Assert.Single(editor.Errors).Line);
            window.Change(1, "Width", "90");
            Assert.DoesNotContain("Width", editor.Text);
            Assert.Equal(["One"], Drawn());
            window.Save();
            Assert.Contains("'Three'>", File.ReadAllText(path));

            // A property Avalonia doesn't have is marked too.
            editor.Type("<Button Content='Three'>", "<Button Contnt='Three'/>");
            window.ApplyTyping();
            Assert.Equal(2, Assert.Single(editor.Errors).Line);

            editor.Type("Contnt", "Content");
            window.ApplyTyping();
            Assert.Empty(editor.Errors);
            Assert.Equal(["Three"], Drawn());
            window.Save();
            Assert.Equal(Xaml.Replace("One", "Three"), File.ReadAllText(path));
            window.Close();
        }
        finally
        {
            folder.Delete(true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task A_file_with_broken_xaml_opens_and_can_be_mended() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var path = Path.Combine(folder.FullName, "a.axaml");
            byte[] bytes = [0xEF, 0xBB, 0xBF, .. "<StackPanel xmlns='https://github.com/avaloniaui'>\n<Button>\n</StackPanel>"u8];
            File.WriteAllBytes(path, bytes);
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            var editor = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);
            Assert.Single(editor.Errors);
            Assert.Equal("a.axaml - Styria", window.Title);
            editor.Type("<Button>", "<Button/>");
            window.ApplyTyping();
            Assert.Empty(editor.Errors);
            window.Save();

            Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(path).Take(3).ToArray());
            Assert.Contains("<Button/>", File.ReadAllText(path));
            window.Close();
        }
        finally
        {
            folder.Delete(true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task Suggestions_follow_what_the_caret_is_in() => Session.Dispatch(() =>
    {
        Assert.Contains("Button", Offered("<"));
        Assert.Contains("Grid.RowDefinitions", Offered("<Gr"));
        Assert.Equal(["Grid"], Offered("</"));

        var attributes = Offered("<Button Content='a' ");
        Assert.Contains("Width", attributes);
        Assert.Contains("Grid.Row", attributes);
        Assert.Contains("Click", attributes);
        Assert.Contains("x:Name", attributes);
        Assert.DoesNotContain("Content", attributes);
        Assert.Contains("Margin", Offered("<Button Mar"));

        Assert.Contains("Center", Offered("<Button HorizontalAlignment='"));
        Assert.Equal(["True", "False"], Offered("<Button IsEnabled=\""));
        Assert.Contains("Red", Offered("<Button Background='R"));
        Assert.Equal(["OnGo"], Offered("<Button Click='"));
        Assert.Contains("{Binding", Offered("<Button Content='{"));

        // Comments and plain text are left alone.
        Assert.Empty(Offered("<!-- <"));
        Assert.Empty(Offered("words"));
    }, CancellationToken.None);

    [Fact]
    public Task Typing_in_the_editor_offers_and_inserts() => Session.Dispatch(() =>
    {
        var editor = new CodeEditor("XML", 2);
        editor.SuggestWith((text, offset, _) => Task.FromResult(XamlPreview.Suggest(text, offset)), "<\"'.{/");
        var window = new Window { Content = editor, Width = 600, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        editor.SetText(Page.Replace("|", ""), fresh: true);
        editor.MoveTo("<Grid>\n    ");
        Dispatcher.UIThread.RunJobs();

        editor.Enter("<");
        editor.Enter("B");
        Assert.Contains("Button", editor.Offered);
        editor.Choose("Button");
        editor.Enter(" ");
        editor.Enter("I");
        editor.Choose("IsEnabled");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("<Button IsEnabled=\"\"", editor.Text);
        // The values follow by themselves.
        Assert.Equal(["True", "False"], editor.Offered);
        editor.Choose("False");
        Assert.Contains("<Button IsEnabled=\"False\"", editor.Text);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public async Task Code_help_knows_the_project_and_the_xaml()
    {
        var help = await CodeHelp.LoadAsync(Notes("Notes.csproj"));
        var path = Notes("MainWindow.axaml.cs");
        XamlClass[] xaml = [new("Notes.MainWindow", [new NamedControl("Heading", "Avalonia.Controls.TextBox")])];
        string Code(string body) => "using Avalonia.Controls;\nusing System.Text.RegularExpressions;\n\nnamespace Notes;\n\n"
            + "public partial class MainWindow : Window\n{\n    public MainWindow() => InitializeComponent();\n\n"
            + "    [GeneratedRegex(\"a\")]\n    private static partial Regex Letter();\n\n"
            + "    private void OnDismissed(object? sender, System.EventArgs e)\n    {\n        " + body + "\n    }\n}\n";

        // A named control, InitializeComponent and a source generator's work are all known.
        var errors = await help.ErrorsAsync(path, Code("Heading.Text = new NoteViewModel().ToString();"), xaml);
        Assert.True(errors.Count == 0, string.Join("\n", errors));

        var error = Assert.Single(await help.ErrorsAsync(path, Code("Heading.Txt = \"\";"), xaml));
        Assert.Equal(15, error.Line);
        Assert.Contains("Txt", error.Message);

        async Task<CodeCompletions?> Ask(string body, char typed)
        {
            var text = Code(body);
            return await help.CompleteAsync(path, text, text.IndexOf(body, StringComparison.Ordinal) + body.Length, typed, xaml);
        }

        Assert.Contains("Text", (await Ask("Heading.", '.'))!.Words);
        Assert.Contains("Heading", (await Ask("Hea", 'a'))!.Words);
        Assert.Null(await Ask("// Hea", 'a'));
    }

    [Fact]
    public Task The_code_tab_marks_compile_errors_and_suggests() => Session.Dispatch(async () =>
    {
        var window = new MainWindow(Notes("MainWindow.axaml")) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await window.CodeHelpLoading;
        await window.CodeChecking;
        var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>()
            .First(t => t.ItemCount == 4);
        tabs.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        await window.CodeChecking;
        var editor = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);
        Assert.Empty(editor.Errors);

        editor.MoveTo("InitializeComponent();");
        editor.Enter("\n    void Probe() { Console");
        editor.Enter(".");
        await editor.Completing;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("WriteLine", editor.Offered);
        editor.Choose("WriteLine");
        editor.Enter("(nothing); }");
        window.ApplyTyping();
        await window.CodeChecking;
        Assert.Contains("nothing", Assert.Single(editor.Errors).Message);
        return true;
    }, CancellationToken.None);

    [Fact]
    public void Build_output_is_read_for_its_errors()
    {
        var errors = ProjectBuild.Parse(
            "C:\\a\\Main.axaml(11,14,11,14): Avalonia error AVLN2000: Unable to resolve 'Headin'. Line 11, position 14. [C:\\a\\N.csproj]\r\n"
            + "C:\\a (x)\\Main.axaml.cs(7,49): error CS1002: ; expected [C:\\a\\N.csproj]\r\n"
            + "C:\\a (x)\\Main.axaml.cs(7,49): error CS1002: ; expected [C:\\a\\N.csproj]\r\n"
            + "MSBUILD : error MSB1009: Project file does not exist.\r\n"
            + "C:\\a\\Other.cs(1,1): warning CS0168: unused [C:\\a\\N.csproj]\r\n");

        Assert.Equal(
        [
            new BuildError("C:\\a\\Main.axaml", 11, 14, "Unable to resolve 'Headin'."),
            new BuildError("C:\\a (x)\\Main.axaml.cs", 7, 49, "; expected"),
            new BuildError(null, 0, 0, "Project file does not exist."),
        ], errors);
    }

    [Fact]
    public Task Saving_builds_the_project_and_marks_what_the_build_finds() => Session.Dispatch(async () =>
    {
        // A copy of the sample, as this writes to it and builds it.
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            foreach (var file in Directory.GetFiles(Path.GetDirectoryName(Notes("Notes.csproj"))!))
                File.Copy(file, Path.Combine(folder.FullName, Path.GetFileName(file)));
            var restore = System.Diagnostics.Process.Start("dotnet", ["build", folder.FullName, "-v:q", "-nodeReuse:false"]);
            await restore.WaitForExitAsync();
            var window = new MainWindow(Path.Combine(folder.FullName, "MainWindow.axaml")) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            await window.CodeHelpLoading;
            var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>()
                .First(t => t.ItemCount == 4);
            tabs.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            var xaml = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);

            // Only the build knows this binding is wrong.
            xaml.Type("{Binding Heading}", "{Binding Headin}");
            window.ApplyTyping();
            Assert.Empty(xaml.Errors);
            window.Save();
            await window.Building;
            Assert.Contains("Headin", Assert.Single(xaml.Errors).Message);

            xaml.Type("Headin}", "Heading}");
            Assert.Empty(xaml.Errors);
            window.ApplyTyping();
            window.Save();
            await window.Building;
            Assert.Empty(xaml.Errors);
            window.Close();
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Something of the build may still hold a file; the system clears its temporary folder.
            }
        }

        return true;
    }, CancellationToken.None);

    [Theory]
    [InlineData("Exe", "Hello closed. Last line: said by the app")]
    [InlineData("Library", "Hello is a library, so there is no app to start.")]
    public Task Run_saves_builds_and_starts_the_app(string output, string expected) => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var project = Path.Combine(folder.FullName, "Hello.csproj");
            File.WriteAllText(project, $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>{output}</OutputType>"
                + "<TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>");
            var program = Path.Combine(folder.FullName, "Program.cs");
            File.WriteAllText(program, output == "Exe" ? "Console.WriteLine(\"said by the app\");" : "class Nothing;");
            var path = Path.Combine(folder.FullName, "a.axaml");
            File.WriteAllText(path, "<StackPanel xmlns='https://github.com/avaloniaui'><Button/></StackPanel>");
            var first = System.Diagnostics.Process.Start("dotnet", ["build", project, "-v:q", "-nodeReuse:false"]);
            await first.WaitForExitAsync();
            var window = new MainWindow(path);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.Change(1, "Content", "Changed");

            var run = window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Run app");
            await window.Checking;
            if (output == "Library")
            {
                Assert.False(run.IsEnabled);
                Assert.Equal(expected, ToolTip.GetTip(run));
                window.Close();
                return true;
            }

            Assert.True(run.IsEnabled);
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Running;

            Assert.Equal(expected, window.Status);
            Assert.Contains("Changed", File.ReadAllText(path));
            window.Close();
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return true;
    }, CancellationToken.None);

    [Fact]
    public Task A_form_in_a_library_runs_with_the_app_that_uses_it() => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            string Make(string name, string output, string more, string code)
            {
                var here = Directory.CreateDirectory(Path.Combine(folder.FullName, name)).FullName;
                File.WriteAllText(Path.Combine(here, name + ".csproj"),
                    $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutputType>{output}</OutputType>"
                    + "<TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup>"
                    + $"<PackageReference Include=\"Avalonia\" Version=\"12.2.2\" />{more}</ItemGroup></Project>");
                File.WriteAllText(Path.Combine(here, "Code.cs"), code);
                return here;
            }

            // The form says which Application it found itself in, then stops before any window opens.
            var forms = Make("Forms", "Library", "",
                "namespace Forms; public partial class Panel1 : Avalonia.Controls.UserControl { public Panel1() => "
                + "throw new System.InvalidOperationException(\"made in \" + Avalonia.Application.Current!.GetType().Name); }");
            Make("Shell", "Exe", "<ProjectReference Include=\"..\\Forms\\Forms.csproj\" />",
                "public class ShellApp : Avalonia.Application { public static void Main() { } }");
            var path = Path.Combine(forms, "Panel1.axaml");
            File.WriteAllText(path, "<UserControl xmlns='https://github.com/avaloniaui' "
                + "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' x:Class='Forms.Panel1'/>");
            var first = System.Diagnostics.Process.Start(
                "dotnet", ["build", Path.Combine(forms, "Forms.csproj"), "-v:q", "-nodeReuse:false"]);
            await first.WaitForExitAsync();
            var window = new MainWindow(path);
            window.Show();
            Dispatcher.UIThread.RunJobs();

            await window.Checking;
            Assert.False(window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Run app").IsEnabled);

            window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Run form")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.Running;

            Assert.Equal("Panel1 ended with code 1. Failed: InvalidOperationException: made in ShellApp", window.Status);
            window.Close();
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return true;
    }, CancellationToken.None);

    [Fact]
    public Task New_and_save_as_keep_the_class_with_its_file() => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var project = Path.Combine(folder.FullName, "Forms.csproj");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>"
                + "<TargetFramework>net11.0</TargetFramework></PropertyGroup><ItemGroup>"
                + "<PackageReference Include=\"Avalonia\" Version=\"12.2.2\" /></ItemGroup></Project>");
            var views = Directory.CreateDirectory(Path.Combine(folder.FullName, "Views")).FullName;
            File.WriteAllText(Path.Combine(folder.FullName, "Code.cs"), "namespace Forms; public class Nothing;");
            var build = System.Diagnostics.Process.Start("dotnet", ["build", project, "-v:q", "-nodeReuse:false"]);
            await build.WaitForExitAsync();

            var window = new MainWindow(null);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var first = Path.Combine(views, "First.axaml");
            await window.New(first, window: false);
            Assert.Contains("x:Class=\"Forms.Views.First\"", File.ReadAllText(first));
            Assert.Contains("partial class First : UserControl", File.ReadAllText(first + ".cs"));

            var second = Path.Combine(folder.FullName, "Second.axaml");
            await window.SaveAs(second);
            Assert.Contains("x:Class=\"Forms.Second\"", File.ReadAllText(second));
            var code = File.ReadAllText(second + ".cs");
            Assert.Contains("using Forms.Views;", code);
            Assert.Contains("namespace Forms;", code);
            Assert.Contains("public Second() => InitializeComponent();", code);
            Assert.Contains("Second.axaml", window.Title);

            // Both forms build side by side.
            var again = System.Diagnostics.Process.Start("dotnet", ["build", project, "-v:q", "-nodeReuse:false"]);
            await again.WaitForExitAsync();
            Assert.Equal(0, again.ExitCode);

            await window.New(second, window: true);
            Assert.Contains("is already there", window.Status);
            window.Close();
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return true;
    }, CancellationToken.None);

    [Fact]
    public Task Panels_close_come_back_float_and_are_remembered() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            var kept = Path.Combine(folder.FullName, "layout.json");
            var path = Path.Combine(AppContext.BaseDirectory, "sign-in.axaml");
            MainWindow Show()
            {
                var shown = new MainWindow(path, kept) { Width = 1200, Height = 760 };
                shown.Show();
                Dispatcher.UIThread.RunJobs();
                return shown;
            }

            string[] names = ["Toolbox", "Project", "Tree", "Properties", "Events", "Problems"];
            var window = Show();
            Assert.All(names, n => Assert.True(window.IsPanelShown(n), n));
            foreach (var name in names)
            {
                window.HidePanel(name);
                Dispatcher.UIThread.RunJobs();
                Assert.False(window.IsPanelShown(name), name);
                window.ShowPanel(name);
                Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsPanelShown(name), name);
            }

            // All of them away leaves the views, and each can still come back.
            foreach (var name in names)
                window.HidePanel(name);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>(), t => t.ItemCount == 4);
            foreach (var name in names)
            {
                window.ShowPanel(name);
                Dispatcher.UIThread.RunJobs();
                Assert.True(window.IsPanelShown(name), name);
            }

            window.ResetLayout();
            window.HidePanel("Tree");
            window.Close();

            var again = Show();
            Assert.False(again.IsPanelShown("Tree"));
            Assert.True(again.IsPanelShown("Toolbox"));
            again.ResetLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.All(names, n => Assert.True(again.IsPanelShown(n), n));

            // A panel that floats is remembered as floating.
            var layout = again.Layout with
            {
                Windows = [new SavedWindow(40, 50, 300, 400, new SavedDock("tabs", Panels: ["Tree"]))],
                Main = new SavedDock("split", Children: [new SavedDock("centre"),
                    new SavedDock("tabs", Panels: ["Toolbox", "Project", "Properties", "Events", "Problems"])]),
            };
            File.WriteAllText(kept, System.Text.Json.JsonSerializer.Serialize(layout));
            again.Close();
            File.WriteAllText(kept, System.Text.Json.JsonSerializer.Serialize(layout));
            var floating = Show();
            Assert.True(floating.IsPanelShown("Tree"));
            Assert.Equal(["Tree"], Assert.Single(floating.Layout.Windows).Content.Panels!);
            floating.Close();

            // A file that makes no sense is passed over.
            File.WriteAllText(kept, "{\"Main\":{\"Kind\":\"tabs\",\"Panels\":[\"Tree\",\"Tree\"]},\"Hidden\":[],\"Windows\":[]}");
            var usual = Show();
            Assert.All(names, n => Assert.True(usual.IsPanelShown(n), n));
            usual.Close();
        }
        finally
        {
            folder.Delete(true);
        }

        return true;
    }, CancellationToken.None);

    [Fact]
    public Task Problems_are_listed_and_lead_to_their_line() => Session.Dispatch(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "sign-in.axaml");
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.Problems);
        var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>()
            .First(t => t.ItemCount == 4);
        tabs.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        var xaml = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);

        xaml.Type("<Button", "<Buton");
        window.ApplyTyping();
        var problem = Assert.Single(window.Problems);
        Assert.StartsWith("sign-in.axaml, line ", problem.ToString());

        tabs.SelectedIndex = 0;
        window.GoTo(problem);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal(problem.Line, xaml.Caret.Line);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_toolbox_shows_icons_and_lights_the_selected_kind() => Session.Dispatch(() =>
    {
        var window = new MainWindow(Path.Combine(AppContext.BaseDirectory, "sign-in.axaml")) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var buttons = window.GetVisualDescendants().OfType<Button>()
            .Where(b => XamlPreview.Palette.Any(i => i.Name == AutomationProperties.GetName(b))).ToList();

        Assert.Equal(XamlPreview.Palette.Count, buttons.Count);
        foreach (var button in buttons)
        {
            var name = AutomationProperties.GetName(button)!;
            Assert.StartsWith(name, (string)ToolTip.GetTip(button)!);
            // One sign from the icon font, not the name in letters.
            Assert.Equal(1, Assert.IsType<TextBlock>(button.Content).Text!.Length);
        }

        Assert.Null(window.LitTool);
        window.Select(Sample.Load().Button("Cancel").Id);
        Assert.Equal("Button", window.LitTool);
        window.Close();
    }, CancellationToken.None);

    [Theory]
    [InlineData("", "local", "using:Notes")]
    [InlineData(" xmlns:local='using:Other'", "notes", "using:Notes")]
    [InlineData(" xmlns:n='clr-namespace:Notes'", "n", null)]
    public void A_project_control_gets_a_prefix_for_its_namespace(string declared, string prefix, string? added)
    {
        var document = XamlDocument.FromBytes(System.Text.Encoding.UTF8.GetBytes(
            $"<StackPanel xmlns='https://github.com/avaloniaui'{declared}/>"));

        var xaml = XamlPreview.Written(document, new PaletteItem("Badge", "<Badge />", "Notes"));

        Assert.Equal($"<{prefix}:Badge />", xaml);
        if (added is not null)
            Assert.Contains($"xmlns:{prefix}=\"{added}\"", document.Text);
    }

    [Fact]
    public Task The_toolbox_offers_the_projects_own_controls() => Session.Dispatch(() =>
    {
        var window = new MainWindow(Notes("MainWindow.axaml")) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var badge = window.GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == "Badge");
        Assert.StartsWith("Notes.Badge", (string)ToolTip.GetTip(badge)!);
        badge.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.StartsWith("●", window.Title);
        Assert.Equal("Notes.Badge", window.LitTool);
        // The window is not offered to itself.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(),
            b => AutomationProperties.GetName(b) == "MainWindow");
        window.Undo();
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_toolbox_offers_the_controls_of_packages_and_can_hide_them() => Session.Dispatch(async () =>
    {
        // A library the designer doesn't have itself, made into a package for this test.
        var folder = Directory.CreateTempSubdirectory("styria");
        try
        {
            string Put(string name, string text)
            {
                var file = Path.Combine(folder.FullName, name);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
                return file;
            }

            async Task Dotnet(params string[] arguments)
            {
                var run = System.Diagnostics.Process.Start("dotnet", [.. arguments, "-v:q", "-nodeReuse:false"]);
                await run.WaitForExitAsync();
                Assert.Equal(0, run.ExitCode);
            }

            var version = $"1.0.0-t{DateTime.UtcNow.Ticks}";
            const string Avalonia = "<PackageReference Include=\"Avalonia\" Version=\"12.2.2\" />";
            var library = Put("Lib/Gauges.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>"
                + $"<TargetFramework>net11.0</TargetFramework><Version>{version}</Version></PropertyGroup>"
                + $"<ItemGroup>{Avalonia}</ItemGroup></Project>");
            Put("Lib/Dial.cs", "namespace Gauges; public class Dial : Avalonia.Controls.Border { }");
            var feed = Path.Combine(folder.FullName, "feed");
            await Dotnet("pack", library, "-o", feed);

            // Unpacked here, so that the machine's own store of packages isn't added to.
            var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            var app = Put("App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>"
                + "<TargetFramework>net11.0</TargetFramework>"
                + $"<RestorePackagesPath>{Path.Combine(folder.FullName, "packages")}</RestorePackagesPath>"
                + $"<RestoreAdditionalProjectFallbackFolders>{usual}</RestoreAdditionalProjectFallbackFolders>"
                + $"<RestoreAdditionalProjectSources>{feed}</RestoreAdditionalProjectSources></PropertyGroup>"
                + $"<ItemGroup>{Avalonia}<PackageReference Include=\"Gauges\" Version=\"{version}\" /></ItemGroup></Project>");
            var path = Put("App/a.axaml", "<StackPanel xmlns='https://github.com/avaloniaui'/>");
            await Dotnet("build", app);

            var layout = Path.Combine(folder.FullName, "layout.json");
            var window = new MainWindow(path, layout) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Button? Dial() => window.GetVisualDescendants().OfType<Button>()
                .SingleOrDefault(b => AutomationProperties.GetName(b) == "Dial");
            Assert.EndsWith("Click to add, or drag onto the design or the tree", (string)ToolTip.GetTip(Dial()!)!);
            Assert.StartsWith("Gauges.Dial, from Gauges", (string)ToolTip.GetTip(Dial()!)!);

            Dial()!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.LitTool == "Gauges.Dial", $"LIT {window.LitTool} Message {window.Status}");

            // What was written builds as part of the app.
            Assert.Contains("xmlns:local=\"using:Gauges\"", XamlText(window));
            window.Save();
            await window.Building;
            Assert.StartsWith("Saved and built", window.Status);

            window.HideTool("Gauges.Dial");
            Dispatcher.UIThread.RunJobs();
            Assert.Null(Dial());
            window.Close();

            // Hidden stays hidden the next time, until asked for.
            var again = new MainWindow(path, layout) { Width = 1200, Height = 760 };
            window = again;
            again.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.Null(Dial());
            again.ShowHiddenTools();
            Dispatcher.UIThread.RunJobs();
            Assert.NotNull(Dial());
            again.Close();
        }
        finally
        {
            try
            {
                folder.Delete(true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return true;
    }, CancellationToken.None);

    [Fact]
    public Task A_library_control_among_avalonias_is_written_without_a_prefix() => Session.Dispatch(() =>
    {
        var window = new MainWindow(Notes("MainWindow.axaml")) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var picker = window.GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == "ColorPicker");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(),
            b => AutomationProperties.GetName(b) is "ChildFitter" or "ManagedFileChooser");

        picker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.Title!.StartsWith('●'), window.Status);
        Assert.Equal("Avalonia.Controls.ColorPicker", window.LitTool);
        window.Undo();
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_move_changes_the_place_or_the_margin() => Placed((preview, fresh, find) =>
    {
        var document = fresh();
        preview.Move(document, find(document, "Button 0"), new Vector(5, -10));
        Assert.Equal("25", Value(document, find(document, "Button 0"), "Canvas.Left"));
        Assert.Equal("20", Value(document, find(document, "Button 0"), "Canvas.Top"));

        // One held from the right and bottom stays held from there.
        preview.Move(document, find(document, "Button 1"), new Vector(5, 5));
        Assert.Equal("5", Value(document, find(document, "Button 1"), "Canvas.Right"));
        Assert.Equal("5", Value(document, find(document, "Button 1"), "Canvas.Bottom"));
        Assert.Null(Value(document, find(document, "Button 1"), "Canvas.Left"));

        var inside = find(document, "Button 3");
        preview.Move(document, inside, new Vector(12, 8));
        Assert.Equal("12,8,0,0", Value(document, inside, "Margin"));
    });

    [Fact]
    public Task A_move_over_another_cell_of_a_grid_goes_to_it() => Placed((preview, fresh, find) =>
    {
        var document = fresh();
        var button = find(document, "Button 2");
        Assert.True(preview.IsFreelyPlaced(document, button));
        var start = preview.ControlFor(button)!.TranslatePoint(new Point(10, 10), preview.Root)!.Value;

        preview.Move(document, button, new Vector(100, 50), start);

        Assert.Equal("1", Value(document, button, "Grid.Column"));
        Assert.Equal("1", Value(document, button, "Grid.Row"));
        Assert.Equal("4", Value(document, button, "Margin"));
    });

    [Fact]
    public Task A_resize_sets_the_size_and_keeps_the_other_edges_still() => Placed((preview, fresh, find) =>
    {
        var document = fresh();
        var first = find(document, "Button 0");
        preview.Resize(document, first, new Thickness(-10, 0, 0, 5));
        Assert.Equal("90", Value(document, first, "Width"));
        Assert.Equal("35", Value(document, first, "Height"));
        Assert.Equal("10", Value(document, first, "Canvas.Left"));
        Assert.Equal("30", Value(document, first, "Canvas.Top"));

        var held = find(document, "Button 1");
        preview.Resize(document, held, new Thickness(0, 0, 6, 0));
        Assert.Equal("86", Value(document, held, "Width"));
        Assert.Equal("4", Value(document, held, "Canvas.Right"));

        var lined = find(document, "Button 4");
        Assert.False(preview.IsFreelyPlaced(document, lined));
        preview.Resize(document, lined, new Thickness(0, 0, 0, 20));
        Assert.NotNull(Value(document, lined, "Height"));
        Assert.Null(Value(document, lined, "Margin"));
    });

    [Fact]
    public Task A_handle_resizes_and_a_drag_moves_on_the_design() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, """
            <Canvas xmlns="https://github.com/avaloniaui" Width="400" Height="300">
              <Border Canvas.Left="50" Canvas.Top="50" Width="100" Height="60" Background="Red" />
            </Canvas>
            """);
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<Canvas>().First(c => c.Focusable);
        Point At(double x, double y) => canvas.TranslatePoint(new Point(x, y), window)!.Value;
        Border Drawn() => window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Background is ISolidColorBrush { Color: var c } && c == Colors.Red);
        Point Corner() => Drawn().TranslatePoint(default, canvas)!.Value;
        void Drag(Point from, Vector by)
        {
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + by / 2, RawInputModifiers.LeftMouseButton);
            window.MouseMove(from + by, RawInputModifiers.LeftMouseButton);
            window.MouseUp(from + by, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }

        var at = Corner();
        Drag(At(at.X + 50, at.Y + 30), new Vector(30, 20));
        Assert.Equal(at + new Vector(30, 20), Corner());

        // It is selected now; its bottom right handle is at its corner.
        at = Corner();
        Drag(At(at.X + 100, at.Y + 60), new Vector(40, 10));
        Assert.Equal(new Size(140, 70), Drawn().Bounds.Size);
        Assert.Equal(at, Corner());

        window.Undo();
        window.Undo();
        window.Close();
        folder.Delete(true);
    }, CancellationToken.None);

    [Fact]
    public void A_pasted_element_is_indented_and_renamed()
    {
        var document = Doc("<StackPanel>\n  <Border>\n    <StackPanel>\n      <Button Name=\"Go1\"\n              Tag=\"a\n  b\" />\n    </StackPanel>\n  </Border>\n</StackPanel>\n");
        var copied = document.Fragment(2);
        Assert.Equal("<StackPanel>\n  <Button Name=\"Go1\"\n          Tag=\"a\n  b\" />\n</StackPanel>", copied);

        var id = document.Paste(0, copied, 1);

        Assert.EndsWith("  </Border>\n  <StackPanel>\n    <Button Name=\"Go2\"\n            Tag=\"a\n  b\" />\n  </StackPanel>\n</StackPanel>\n", document.Text);
        Assert.Equal("StackPanel", document.Elements[id].Name);
    }

    [Theory]
    [InlineData("Canvas", "<Button Canvas.Left=\"5\" />", "<Button Canvas.Left=\"15\" Canvas.Top=\"10\" />")]
    [InlineData("Grid", "<Button Margin=\"4,2\" />", "<Button Margin=\"14,12,4,2\" />")]
    [InlineData("StackPanel", "<Button Margin=\"4\" />", "<Button Margin=\"4\" />")]
    public void A_copy_does_not_hide_what_it_came_from(string panel, string element, string pasted)
    {
        var document = Doc($"<{panel}>\n  {element}\n</{panel}>");

        var id = document.Paste(0, document.Fragment(1), 1);

        Assert.Equal(pasted, document.Fragment(id));
    }

    [Fact]
    public Task Controls_are_copied_cut_pasted_duplicated_and_nudged() => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, """
            <Canvas xmlns="https://github.com/avaloniaui" Width="400" Height="300">
              <Button Canvas.Left="50" Canvas.Top="50" Content="Go" />
              <StackPanel />
            </Canvas>
            """);
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        string Text() => XamlText(window);

        window.Select(1);
        window.DuplicateSelected();
        Assert.Contains("<Button Canvas.Left=\"60\" Canvas.Top=\"60\" Content=\"Go\" />", Text());

        var design = window.GetVisualDescendants().OfType<Canvas>().First(c => c.Focusable);
        design.Focus();
        window.KeyPress(Key.Left, RawInputModifiers.Shift, PhysicalKey.ArrowLeft, null);
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Canvas.Left=\"50\" Canvas.Top=\"61\"", Text());

        window.Select(1);
        await window.CutSelected();
        Assert.DoesNotContain("Canvas.Top=\"50\"", Text());

        // Pasted on a panel, it goes inside.
        window.Select(window.GetVisualDescendants().OfType<TreeViewItem>()
            .Where(i => (string?)i.Header == "StackPanel").Select(i => (int)i.Tag!).Single());
        design.Focus();
        window.KeyPress(Key.V, RawInputModifiers.Control, PhysicalKey.V, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("<StackPanel>", Text());
        Assert.Contains("Canvas.Top=\"50\"", Text());

        for (var i = 0; i < 6; i++)
            window.Undo();
        window.Close();
        folder.Delete(true);
        return true;
    }, CancellationToken.None);

    [Theory]
    [InlineData("Button", "Click")]
    [InlineData("CheckBox", "IsCheckedChanged")]
    [InlineData("TextBox", "TextChanged")]
    [InlineData("ComboBox", "SelectionChanged")]
    [InlineData("Slider", "ValueChanged")]
    [InlineData("Border", "Loaded")]
    public Task Each_kind_of_control_has_a_usual_event(string control, string expected) => Session.Dispatch(() =>
    {
        var document = Doc($"<{control} xmlns=\"https://github.com/avaloniaui\" />");

        Assert.Equal(expected, XamlPreview.DefaultEvent(document, 0));
    }, CancellationToken.None);

    [Fact]
    public Task A_double_click_on_the_design_makes_the_handler() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, """
            <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    x:Class="App.A" Width="400" Height="300">
              <Button Width="200" Height="100" Content="Go" />
            </Window>
            """);
        File.WriteAllText(path + ".cs", """
            using Avalonia.Controls;
            namespace App;
            public partial class A : Window
            {
            }
            """);
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var design = window.GetVisualDescendants().OfType<Canvas>().First(c => c.Focusable);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Go");
        var at = button.TranslatePoint(new Point(100, 50), window)!.Value;

        for (var i = 0; i < 2; i++)
        {
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }

        Dispatcher.UIThread.RunJobs();

        Assert.False(design.IsEffectivelyVisible);
        var code = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible);
        Assert.Contains("void Button_Click(", code.Text);
        window.Undo();
        window.Close();
        folder.Delete(true);
    }, CancellationToken.None);

    [Theory]
    [InlineData("_Save", true, true)]
    [InlineData("Do_n't save", true, false)]
    [InlineData("Cancel", false, false)]
    public Task Closing_with_unsaved_changes_asks_what_to_do(string answer, bool closes, bool saves) =>
        Session.Dispatch(() =>
        {
            var folder = Directory.CreateTempSubdirectory("styria");
            var path = Path.Combine(folder.FullName, "a.axaml");
            File.WriteAllText(path, "<StackPanel xmlns='https://github.com/avaloniaui'><Button /></StackPanel>");
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.Change(1, "Width", "90");

            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.False(closed);
            var dialog = Assert.Single(window.OwnedWindows);
            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == answer)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(closes, closed);
            Assert.Equal(saves, File.ReadAllText(path).Contains("Width", StringComparison.Ordinal));
            if (!closed)
            {
                window.Undo();
                window.Close();
            }

            folder.Delete(true);
        }, CancellationToken.None);

    [Fact]
    public Task The_project_panel_lists_forms_and_opens_them() => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        const string form = "<StackPanel xmlns='https://github.com/avaloniaui'><Button /></StackPanel>";
        File.WriteAllText(Path.Combine(folder.FullName, "a.axaml"), form);
        File.WriteAllText(Path.Combine(folder.FullName, "b.axaml"), form);
        var window = new MainWindow(Path.Combine(folder.FullName, "a.axaml")) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["a.axaml", "b.axaml"], window.ProjectForms);

        await window.OpenFromProject(Path.Combine(folder.FullName, "b.axaml"));
        Assert.Equal("b.axaml - Styria", window.Title);
        window.Close();

        // In a project, the folders under it are looked in too, but not what a build puts there.
        var app = new MainWindow(Notes("MainWindow.axaml"));
        app.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["App.axaml", "MainWindow.axaml"], app.ProjectForms);
        await app.OpenFromProject(Path.Combine(Path.GetDirectoryName(Notes("App.axaml"))!, "App.axaml"));
        Assert.Equal("App.axaml - Styria", app.Title);
        Assert.DoesNotContain("error", app.Status, StringComparison.OrdinalIgnoreCase);
        for (var i = 0; i < app.GetVisualDescendants().OfType<TreeViewItem>().Count(t => t.Tag is int); i++)
        {
            app.Select(i);
            Dispatcher.UIThread.RunJobs();
        }

        app.Close();
        folder.Delete(true);
        return true;
    }, CancellationToken.None);

    [Fact]
    public void A_layout_kept_without_the_project_panel_gets_it_beside_the_tree()
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var kept = Path.Combine(folder.FullName, "layout.json");
        var old = new SavedLayout(new SavedDock("split", Children:
            [new SavedDock("tabs", Panels: ["Toolbox", "Tree"]), new SavedDock("centre")]), ["Events"], []);
        File.WriteAllText(kept, System.Text.Json.JsonSerializer.Serialize(old));
        var panels = new Panels(new Dock.Model.Mvvm.Factory(),
            LayoutPanels.Select(n => new ToolPanel(n, null!)).ToList(),
            new CentrePanel(null!));

        var read = panels.Read(kept);

        Assert.Equal(["Project", "Toolbox", "Tree"], read.Main.Children![0].Panels!);
        Assert.Equal(["Events"], read.Hidden);
        folder.Delete(true);
    }

    [Fact]
    public void A_moved_box_snaps_to_edges_centres_and_gaps()
    {
        Rect panel = new(0, 0, 400, 300), other = new(20, 20, 100, 30);

        var (by, guides) = Snapping.Snap(new Rect(23, 100, 60, 30), null, null, [other], [panel]);
        Assert.Equal(new Vector(-3, 0), by);
        Assert.Equal(new Guide(true, 20, 20, 130), Assert.Single(guides));

        // Beside the other one: a gap from it, and level with it.
        Assert.Equal(new Vector(-2, -3), Snapping.Snap(new Rect(130, 23, 60, 30), null, null, [other], [panel]).By);
        // Centred in the panel.
        Assert.Equal(new Vector(2, -1), Snapping.Snap(new Rect(168, 136, 60, 30), null, null, [], [panel]).By);
        // Out of reach of everything.
        Assert.Empty(Snapping.Snap(new Rect(200, 200, 33, 33), null, null, [other], [panel]).Guides);
    }

    [Fact]
    public void A_resize_snaps_only_the_edge_being_dragged()
    {
        Rect panel = new(0, 0, 400, 300), other = new(20, 20, 100, 30);
        var box = new Rect(22, 100, 95, 30);

        Assert.Equal(new Vector(3, 0), Snapping.Snap(box, 1, 0, [other], [panel]).By);
        Assert.Equal(new Vector(-2, 0), Snapping.Snap(box, -1, 0, [other], [panel]).By);
    }

    [Fact]
    public Task A_drag_on_the_design_snaps_to_a_neighbour() => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, """
            <Canvas xmlns="https://github.com/avaloniaui" Width="400" Height="300">
              <Border Canvas.Left="30" Canvas.Top="30" Width="100" Height="60" Background="Blue" />
              <Border Canvas.Left="60" Canvas.Top="150" Width="70" Height="40" Background="Red" />
            </Canvas>
            """);
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Border Drawn() => window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Background is ISolidColorBrush { Color: var c } && c == Colors.Red);
        var from = Drawn().TranslatePoint(new Point(35, 20), window)!.Value;
        var to = from + new Vector(-27, 0);

        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(-12, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.Contains(window.Guides, g => g is { Upright: true });
        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(window.Guides);
        Assert.Contains("Canvas.Left=\"30\" Canvas.Top=\"150\"", XamlText(window));
        window.Undo();
        window.Close();
        folder.Delete(true);
    }, CancellationToken.None);

    [Fact]
    public void Copied_controls_are_told_apart()
    {
        Assert.Equal(["<local:A />", "<B>\n  <C />\n</B>"], XamlDocument.Split("<local:A />\n<B>\n  <C />\n</B>"));
        Assert.Equal(["<A />"], XamlDocument.Split("<A />"));
        Assert.Equal(["<A>"], XamlDocument.Split("<A>"));
    }

    [Fact]
    public Task Several_controls_are_handled_together() => Session.Dispatch(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, """
            <Canvas xmlns="https://github.com/avaloniaui" Width="400" Height="300">
              <Border Canvas.Left="30" Canvas.Top="30" Width="100" Height="40" Background="Blue" />
              <Border Canvas.Left="60" Canvas.Top="150" Width="70" Height="20" Background="Red" />
            </Canvas>
            """);
        var window = new MainWindow(path) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Border Drawn(Color color) => window.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Background is ISolidColorBrush { Color: var c } && c == color);
        Point Middle(Color color) => Drawn(color).TranslatePoint(new Point(10, 10), window)!.Value;
        void Click(Point at, RawInputModifiers keys = RawInputModifiers.None)
        {
            window.MouseDown(at, MouseButton.Left, keys);
            window.MouseUp(at, MouseButton.Left, keys);
            Dispatcher.UIThread.RunJobs();
        }

        Click(Middle(Colors.Red));
        Click(Middle(Colors.Blue), RawInputModifiers.Control);
        Assert.Equal([1, 2], window.Selection);

        // By the last one clicked.
        window.Align(Alignment.Left);
        window.MatchSize(true, false);
        Assert.Equal([1, 2], window.Selection);
        Assert.Contains("Canvas.Left=\"30\" Canvas.Top=\"150\" Width=\"100\"", XamlText(window));

        window.Nudge(new Vector(5, 0));
        Assert.Equal(2, XamlText(window).Split("Canvas.Left=\"35\"").Length - 1);

        // A drag of one takes both.
        var from = Middle(Colors.Red);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Vector(20, 0), RawInputModifiers.LeftMouseButton);
        window.MouseMove(from + new Vector(40, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(from + new Vector(40, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, XamlText(window).Split("Canvas.Left=\"75\"").Length - 1);
        Assert.Equal(2, window.Selection.Count);

        window.DuplicateSelected();
        Assert.Equal([3, 4], window.Selection);
        window.DeleteSelected();
        Assert.Equal(2, XamlText(window).Split("<Border").Length - 1);

        // A click on one of several leaves just that one.
        window.Select(1);
        window.Toggle(2);
        Click(Middle(Colors.Blue));
        Assert.Equal([1], window.Selection);

        for (var i = 0; i < 9; i++)
            window.Undo();
        window.Close();
        folder.Delete(true);
        return true;
    }, CancellationToken.None);

    [Fact]
    public void A_write_that_fails_leaves_the_file_as_it_was()
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        File.WriteAllText(path, "old");
        // Someone's own file, with the name a temporary one might have had.
        File.WriteAllText(path + ".saving", "theirs");

        // Held open by another, so that it can't be replaced.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failure = Record.Exception(() => SafeFile.Write(path, "new"u8));
            if (OperatingSystem.IsWindows())
                Assert.True(failure is IOException or UnauthorizedAccessException, failure?.ToString());
        }

        if (OperatingSystem.IsWindows())
            Assert.Equal("old", File.ReadAllText(path));
        File.SetAttributes(path, FileAttributes.ReadOnly);
        Assert.Throws<UnauthorizedAccessException>(() => SafeFile.Write(path, "newer"u8));
        File.SetAttributes(path, FileAttributes.Normal);

        SafeFile.Write(path, "newest"u8);

        Assert.Equal("newest", File.ReadAllText(path));
        Assert.Equal("theirs", File.ReadAllText(path + ".saving"));
        Assert.Equal(["a.axaml", "a.axaml.saving"], folder.GetFiles().Select(f => f.Name).Order());
        folder.Delete(true);
    }

    [Theory]
    [InlineData("_Restore")]
    [InlineData("_Discard")]
    public Task Unsaved_work_is_offered_back_after_a_crash(string answer) => Session.Dispatch(() =>
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var path = Path.Combine(folder.FullName, "a.axaml");
        const string original = "<StackPanel xmlns='https://github.com/avaloniaui'><Button /></StackPanel>";
        File.WriteAllText(path, original);
        var layout = Path.Combine(folder.FullName, "own", "layout.json");
        var kept = Path.Combine(folder.FullName, "own", "recovery");
        MainWindow Start(string? open)
        {
            var w = new MainWindow(open, layout) { Width = 1200, Height = 760 };
            w.Show();
            Dispatcher.UIThread.RunJobs();
            return w;
        }

        // This one is never closed, as after a crash.
        var lost = Start(path);
        lost.Change(1, "Width", "90");
        lost.BackUp();
        Assert.Single(Directory.GetFiles(kept));
        Assert.Equal(original, File.ReadAllText(path));
        lost.Hide();

        // Started with no file, it still says what was left.
        var next = Start(null);
        var dialog = Assert.Single(next.OwnedWindows);
        dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == answer)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        if (answer == "_Discard")
        {
            Assert.Empty(Directory.GetFiles(kept));
            next.Close();
            folder.Delete(true);
            return;
        }

        Assert.StartsWith("●", next.Title);
        Assert.Contains("Width=\"90\"", XamlText(next));
        // Undo is back to the file, and then there is nothing to keep.
        next.Undo();
        next.BackUp();
        Assert.Empty(Directory.GetFiles(kept));
        next.Redo();
        next.BackUp();
        Assert.Single(Directory.GetFiles(kept));
        next.Save();
        Assert.Empty(Directory.GetFiles(kept));
        Assert.Contains("Width=\"90\"", File.ReadAllText(path));
        next.Close();
        folder.Delete(true);
    }, CancellationToken.None);

    [Fact]
    public void Contributors_are_read_from_the_list()
    {
        var groups = Styria.App.About.Credits("## People\n<!--\n- **No**: in a comment\n-->\n- **Zed**: a\n"
            + "- **Bea** ([@amy](https://a.example)): b: c\n- **[Carl](https://c.example)**: d\nnot a line\n");

        var people = Assert.Single(groups).People;
        Assert.Equal(["@amy", "Carl", "Zed"], people.Select(p => p.Shown));
        Assert.Equal("Bea: b: c", people[0].About);
        Assert.Equal("https://c.example", people[1].Url);
    }

    [Fact]
    public Task The_about_window_has_its_tabs_and_lists_what_it_is_built_from() => Session.Dispatch(() =>
    {
        var components = Styria.App.About.Components();
        Assert.Contains(components, c => c.Name == "Avalonia" && c.License == "MIT");
        Assert.Contains(components, c => c.Name == "Phosphor Icons");
        Assert.All(components, c => Assert.NotEmpty(c.Text));
        Assert.NotEmpty(Styria.App.About.Credits(Styria.App.About.Built("CONTRIBUTORS.md")!));
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", Styria.App.About.Built("LICENSE"));

        var window = new AboutWindow();
        window.Show();
        var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>().Single();
        Dispatcher.UIThread.RunJobs();
        // The first tab is filled as the window opens.
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "A visual designer for Avalonia XAML.");
        for (var i = 1; i < 4; i++)
        {
            tabs.SelectedIndex = i;
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Single(window.GetVisualDescendants().OfType<ListBox>());
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task F1_opens_the_guide_and_every_section_can_be_reached() => Session.Dispatch(() =>
    {
        var window = new MainWindow(null) { Width = 1200, Height = 760 };
        window.Show();
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Dispatcher.UIThread.RunJobs();

        var guide = Assert.IsType<GuideWindow>(Assert.Single(window.OwnedWindows));
        var titles = Styria.App.UserGuide.Sections.Select(s => s.Title).Append(Styria.App.UserGuide.KeysTitle).ToList();
        for (var i = 0; i < titles.Count; i++)
        {
            guide.GoTo(i);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(i, guide.Section);
        }

        guide.Close();
        Assert.Empty(window.OwnedWindows);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_guide_names_every_panel_control_and_shortcut() => Session.Dispatch(() =>
    {
        var text = string.Join('\n', Styria.App.UserGuide.Sections.SelectMany(s => s.Text));
        foreach (var panel in GuidePanels)
            Assert.Contains($"• {panel}:", text);

        // Every key a menu shows is in the list of keys.
        var window = new MainWindow(null);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var listed = Styria.App.UserGuide.Shortcuts.Select(s => s.Key).ToList();
        var menu = window.GetVisualDescendants().OfType<Menu>().First();
        static IEnumerable<MenuItem> Items(ItemsControl of) =>
            of.Items.OfType<MenuItem>().SelectMany(i => Items(i).Prepend(i));
        var gestures = Items(menu).Select(i => i.InputGesture).OfType<KeyGesture>().ToList();
        Assert.True(gestures.Count > 10);
        Assert.All(gestures, g => Assert.Contains(g.ToString(), listed));
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_drop_goes_in_the_gap_under_the_pointer() => OnScreen((document, preview) =>
    {
        var panel = document.Elements.First(e => e.LocalName == "StackPanel").Id;
        var check = document.Elements.Single(e => e.LocalName == "CheckBox").Id;

        var above = preview.DropAt(document, Middle(preview, check, 0.2))!;
        var below = preview.DropAt(document, Middle(preview, check, 0.8))!;

        // The text block and the two boxes come first.
        Assert.Equal((panel, 3), (above.ParentId, above.Index));
        Assert.Equal((panel, 4), (below.ParentId, below.Index));
        Assert.True(above.Mark.Y < below.Mark.Y);
    });

    [Fact]
    public Task A_row_takes_drops_from_left_to_right() => OnScreen((document, preview) =>
    {
        var cancel = document.Button("Cancel");

        var target = preview.DropAt(document, Middle(preview, document.Button("Sign in").Id), cancel.Id)!;

        Assert.Equal(cancel.ParentId, target.ParentId);
        Assert.Equal(1, target.Index);
    });

    [Fact]
    public Task A_panel_is_not_dropped_into_itself() => OnScreen((document, preview) =>
    {
        var row = document.Button("Cancel").ParentId!.Value;

        var target = preview.DropAt(document, Middle(preview, document.Button("Cancel").Id), row)!;

        Assert.Equal(document.Elements[row].ParentId, target.ParentId);
    });

    [Fact]
    public Task Every_control_is_traced_to_its_element() => OnScreen((document, preview) =>
    {
        foreach (var element in document.Elements.Where(e => e.LocalName is "TextBlock" or "TextBox"
            or "CheckBox" or "Button" or "StackPanel" or "Window"))
        {
            var control = preview.ControlFor(element.Id);
            Assert.True(control is not null, $"No control for {element.Name} on line {element.Line}");
            Assert.Equal(element.Id, preview.ElementOf(control));
        }
    });

    [Fact]
    public Task A_click_on_a_control_selects_it_not_its_template() => OnScreen((document, preview) =>
    {
        var id = document.Button("Cancel").Id;
        var button = preview.ControlFor(id)!;
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), preview.Root);

        Assert.Equal(id, preview.HitTest(middle!.Value)?.ElementId);
    });

    [Fact]
    public Task A_click_on_empty_space_selects_the_window() => OnScreen((_, preview) =>
        Assert.Equal(0, preview.HitTest(new Point(2, 2))?.ElementId));

    private static Task OnScreen(Action<XamlDocument, XamlPreview> test) => Session.Dispatch(() =>
    {
        var document = Sample.Load();
        var preview = XamlPreview.Load(document);
        var window = new Window { Content = preview.Root, Width = 600, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        test(document, preview);
        window.Close();
    }, CancellationToken.None);

    private static Suggestions? At(string typed)
    {
        var text = Page.Replace("|", typed + "|");
        var offset = text.IndexOf('|');
        return XamlPreview.Suggest(text.Remove(offset, 1), offset, _ => ["OnGo"]);
    }

    private static List<string> Offered(string typed) => At(typed)?.Items.Select(i => i.Text).ToList() ?? [];

    private static string Notes(string file) => Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples", "Notes", file));

    private static Task Placed(Action<XamlPreview, Func<XamlDocument>, Func<XamlDocument, string, int>> test) =>
        Session.Dispatch(() =>
        {
            XamlDocument Fresh() => XamlDocument.FromBytes(System.Text.Encoding.UTF8.GetBytes(Places));
            var preview = XamlPreview.Load(Fresh());
            var window = new Window { Content = preview.Root, Width = 600, Height = 500 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            // The nth element of a kind, as "Button 2".
            test(preview, Fresh, (document, which) => document.Elements
                .Where(e => e.LocalName == which.Split(' ')[0]).ElementAt(int.Parse(which.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture)).Id);
            window.Close();
        }, CancellationToken.None);

    private static string? Value(XamlDocument document, int id, string name) =>
        document.Elements[id].Attributes.FirstOrDefault(a => a.Name == name)?.Value;

    private static XamlDocument Doc(string xaml) =>
        XamlDocument.FromBytes(System.Text.Encoding.UTF8.GetBytes(xaml));

    private static string XamlText(MainWindow window)
    {
        var tabs = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>().First(s => s.ItemCount == 4);
        tabs.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        var text = window.GetVisualDescendants().OfType<CodeEditor>().Single(e => e.IsEffectivelyVisible).Text;
        tabs.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        return text;
    }

    private static Point Middle(XamlPreview preview, int id, double down = 0.5)
    {
        var control = preview.ControlFor(id)!;
        return control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height * down), preview.Root)!.Value;
    }
}
