using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using DocRegistry.Core;

[assembly: AvaloniaTestApplication(typeof(DocRegistry.Tests.TestApp))]

namespace DocRegistry.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().WithInterFont().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class WindowTests
{
    [AvaloniaFact]
    public async Task Waiting_for_a_busy_journal_shows_progress_and_can_be_canceled_without_writing()
    {
        var directory = Path.Combine(Path.GetTempPath(), "docregistry-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "journal.csv");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), path);
        var original = File.ReadAllBytes(path);
        var window = new MainWindow();
        try
        {
            window.Show();
            await Until(() => Get<ListBox>(window, "CatalogList").ItemCount == 43 && Get<Button>(window, "BrowseButton").IsEnabled);
            await LoadJournal(window, path);
            Get<TextBox>(window, "OrgBox").Text = "АБВГ";
            Get<TextBox>(window, "FioBox").Text = "Иванов Иван Иванович";
            Get<TextBox>(window, "EskdBox").Text = "301121";
            Get<TextBox>(window, "NameBox").Text = "Корпус";
            Get<TextBox>(window, "ProjectBox").Text = "Проект";
            await Until(() => Get<Button>(window, "RegisterButton").IsEnabled);
            using var journalLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            Click(window, "RegisterButton");
            await Until(() => Get<TextBlock>(window, "ProgressText").Text!.Contains("Ожидание освобождения"));
            Assert.True(Get<StackPanel>(window, "ProgressPanel").IsVisible);
            Assert.True(Get<ProgressBar>(window, "JournalProgressBar").IsIndeterminate);
            Assert.True(Get<Button>(window, "CancelOperationButton").IsEffectivelyEnabled);
            Assert.False(Get<TextBox>(window, "FioBox").IsEffectivelyEnabled);
            Click(window, "CancelOperationButton");
            await Until(() => Get<Button>(window, "BrowseButton").IsEnabled);
            Assert.False(Get<StackPanel>(window, "ProgressPanel").IsVisible);
            Assert.Equal("Регистрация отменена.", Get<TextBlock>(window, "StatusText").Text);
            Assert.DoesNotContain("registered", Get<TextBlock>(window, "PreviewText").Classes);
            Assert.Equal(original, File.ReadAllBytes(path));
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Code_field_drives_classifier_and_execution_confirms_the_committed_number()
    {
        var directory = Path.Combine(Path.GetTempPath(), "docregistry-execution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "журнал.csv");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), path);
        var window = new MainWindow();
        try
        {
            window.Show();
            var list = Get<ListBox>(window, "CatalogList");
            await Until(() => list.ItemCount == 43 && Get<Button>(window, "BrowseButton").IsEnabled);
            await LoadJournal(window, path);
            Get<TextBox>(window, "OrgBox").Text = "АБВГ";
            Get<TextBox>(window, "FioBox").Text = "Иванов Иван Иванович";
            Get<TextBox>(window, "EskdBox").Text = "301121";
            await Until(() => list.SelectedItem is EskdEntry { Code: "301121" });
            Get<TextBox>(window, "EskdBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.Equal("С наружной поверхностью цилиндрической", Get<TextBox>(window, "NameBox").Text);
            Get<TextBox>(window, "ProjectBox").Text = "Проект исполнения";
            var numbers = Get<ComboBox>(window, "NumberBox");
            await Until(() => Get<Button>(window, "RegisterButton").IsEnabled);
            var choices = numbers.Items.OfType<NumberChoice>().ToArray();
            Assert.Contains(choices, item => item.IsHeader && item.Label == "Без исполнения");
            Assert.Contains(choices, item => item.IsHeader && item.Label == "С исполнением");
            numbers.SelectedItem = choices.Single(item => !item.IsHeader && item.Number == 1);
            await Until(() => Get<ComboBox>(window, "ExecutionBox").SelectedItem as string == "02");
            Assert.Equal("АБВГ.301121.001-02", Get<TextBlock>(window, "PreviewText").Text);
            Assert.DoesNotContain("registered", Get<TextBlock>(window, "PreviewText").Classes);
            Click(window, "RegisterButton");
            await Until(() => Get<Button>(window, "BrowseButton").IsEnabled);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Зарегистрирован АБВГ.301121.001-02", Get<TextBlock>(window, "PreviewText").Text);
            Assert.Contains("registered", Get<TextBlock>(window, "PreviewText").Classes);
            Assert.Equal(Color.Parse("#16803D"), ((ISolidColorBrush)Get<TextBlock>(window, "PreviewText").Foreground!).Color);
            Assert.Equal("04", Get<ComboBox>(window, "ExecutionBox").SelectedItem);
            Assert.False(Get<Border>(window, "FeedbackPanel").IsVisible);
            Assert.Equal("АБВГ.301121.001-02", new CsvJournal().Read(path).Rows[^1][1]);
            Get<TextBox>(window, "EskdBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            await Until(() => list.ItemCount == 43);
            Assert.DoesNotContain("registered", Get<TextBlock>(window, "PreviewText").Classes);
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Window_loads_csv_registers_document_and_keeps_result_visible()
    {
        var directory = Path.Combine(Path.GetTempPath(), "docregistry-window-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "журнал.csv");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), path);
        var window = new MainWindow();
        try
        {
            window.Show();
            using var text = new TextLayout("Регистрация КД", new Typeface(Get<TextBox>(window, "FioBox").FontFamily), 12, Brushes.Black);
            Assert.True(text.Height > 10 && text.Width > 50,
                $"Шрифт должен отображать русский текст. Высота {text.Height}, ширина {text.Width}.");
            Get<TextBox>(window, "JournalPathBox").Text = path;
            Get<TextBox>(window, "JournalPathBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await Until(() => Get<Button>(window, "BrowseButton").IsEnabled);
            Assert.False(Get<Border>(window, "FeedbackPanel").IsVisible);
            Get<TextBox>(window, "OrgBox").Text = "АБВГ";
            Get<TextBox>(window, "EskdBox").Text = "301121";
            Get<TextBox>(window, "FioBox").Text = "Иванов Иван Иванович";
            Get<TextBox>(window, "DivisionBox").Text = "Отдел";
            Get<TextBox>(window, "NameBox").Text = "Корпус";
            Get<TextBox>(window, "ProjectBox").Text = "Новый проект";
            await Until(() => Get<Button>(window, "RegisterButton").IsEnabled);
            Assert.Equal("АБВГ.301121.002", Get<TextBlock>(window, "PreviewText").Text);
            var panel = Get<Border>(window, "DesignationPanel");
            Assert.Single(panel.GetVisualDescendants().OfType<TextBlock>());
            var catalog = Get<Border>(window, "CatalogBorder");
            Assert.Equal(720, window.Width);
            Assert.True(catalog.Bounds.Width > 650, "Классификатор должен занимать всю ширину формы.");
            Assert.True(Get<TextBox>(window, "EskdBox").Bounds.Width > 150);
            var journalTop = Get<TextBox>(window, "JournalPathBox").TranslatePoint(default, window);
            var fioTop = Get<TextBox>(window, "FioBox").TranslatePoint(default, window);
            Assert.True(journalTop is { } filePoint && fioTop is { } fioPoint && filePoint.Y < fioPoint.Y);
            Assert.Null(window.FindControl<Button>("OrgCodesButton"));
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Left, Get<ComboBox>(window, "NumberBox").HorizontalContentAlignment);
            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Left, Get<ComboBox>(window, "ExecutionBox").HorizontalContentAlignment);
            Click(window, "RegisterButton");
            await Until(() => Get<Button>(window, "BrowseButton").IsEnabled);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Зарегистрирован АБВГ.301121.002", Get<TextBlock>(window, "PreviewText").Text);
            Assert.Equal(Color.Parse("#16803D"), ((ISolidColorBrush)Get<TextBlock>(window, "PreviewText").Foreground!).Color);
            Assert.False(Get<Border>(window, "FeedbackPanel").IsVisible);
            Assert.Equal("", Get<TextBox>(window, "NameBox").Text);
            Assert.Equal("Иванов Иван Иванович", Get<TextBox>(window, "FioBox").Text);
            var row = new CsvJournal().Read(path).Rows[^1];
            Assert.Equal("Корпус", row[0]);
            Assert.Equal("Отдел", row[5]);
            Assert.True(window.IsVisible);
            window.Height = window.MinHeight;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var catalogBottom = catalog.TranslatePoint(new Point(0, catalog.Bounds.Height), window);
            var projectGroup = (Control)Get<TextBox>(window, "ProjectBox").Parent!;
            var projectTop = projectGroup.TranslatePoint(default, window);
            Assert.True(catalogBottom is { } bottom && projectTop is { } top && bottom.Y <= top.Y,
                "Классификатор и поля документа должны помещаться при минимальной высоте окна.");
        }
        finally
        {
            window.Close();
            Directory.Delete(directory, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Reopened_window_starts_with_empty_fields_and_waits_for_manual_csv_selection()
    {
        var directory = Path.Combine(Path.GetTempPath(), "docregistry-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "journal.csv");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), path);
        var original = File.ReadAllBytes(path);
        var first = new MainWindow();
        MainWindow? second = null;
        try
        {
            first.Show();
            await Until(() => Get<ListBox>(first, "CatalogList").ItemCount == 43);
            await LoadJournal(first, path);
            Get<TextBox>(first, "OrgBox").Text = "АБВГ";
            Get<TextBox>(first, "FioBox").Text = "Иванов Иван Иванович";
            Get<TextBox>(first, "DivisionBox").Text = "Отдел";
            Get<TextBox>(first, "EskdBox").Text = "301121";
            Get<TextBox>(first, "NameBox").Text = "Корпус";
            Get<TextBox>(first, "ProjectBox").Text = "Проект";
            await Until(() => Get<Button>(first, "RegisterButton").IsEnabled);
            first.Close();

            second = new MainWindow();
            second.Show();
            await Until(() => Get<ListBox>(second, "CatalogList").ItemCount == 43);
            foreach (var field in new[] { "JournalPathBox", "OrgBox", "FioBox", "DivisionBox", "EskdBox", "NameBox", "ProjectBox", "AccountingBox", "FirstUseBox", "SummaryBox" })
                Assert.True(string.IsNullOrEmpty(Get<TextBox>(second, field).Text), $"Поле {field} должно быть пустым при новом запуске.");
            Assert.False(Get<Button>(second, "RegisterButton").IsEnabled);
            Assert.False(Get<StackPanel>(second, "ProgressPanel").IsVisible);
            Assert.True(string.IsNullOrEmpty(Get<TextBlock>(second, "PreviewText").Text));
            Assert.Equal(original, File.ReadAllBytes(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(directory));
        }
        finally
        {
            first.Close();
            second?.Close();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task LoadJournal(Window window, string path)
    {
        Get<TextBox>(window, "JournalPathBox").Text = path;
        Get<TextBox>(window, "JournalPathBox").RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Until(() => Get<Button>(window, "BrowseButton").IsEnabled);
        Assert.False(Get<Border>(window, "FeedbackPanel").IsVisible);
    }

    private static T Get<T>(Window window, string name) where T : Control => window.FindControl<T>(name)!;

    private static void Click(Window window, string name) =>
        Get<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task Until(Func<bool> condition)
    {
        for (var index = 0; index < 500 && !condition(); index++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Assert.True(condition(), "Ожидаемое состояние окна не наступило.");
    }
}
