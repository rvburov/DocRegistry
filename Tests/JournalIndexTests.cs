using System.Text;
using DocRegistry.Core;

namespace DocRegistry.Tests;

public sealed class JournalIndexTests : IDisposable
{
    private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "docregistry-index-" + Guid.NewGuid().ToString("N"));
    private readonly CsvJournal _service = new();
    private readonly RegistrationInput _input = new("АБВГ", "301121", "Корпус", "Проект", "Иванов Иван Иванович");
    private string Path => System.IO.Path.Combine(_directory, "journal.csv");

    public JournalIndexTests()
    {
        Directory.CreateDirectory(_directory);
        File.Copy(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), Path);
    }

    [Fact]
    public async Task Index_matches_existing_numbering_and_remains_a_snapshot()
    {
        var before = await _service.LoadIndexAsync(Path);
        var series = before.GetSeries("АБВГ", "301121");
        Assert.Equal(5, before.RowCount);
        Assert.Equal(2, before.SeriesCount);
        Assert.Equal(2, series.FirstFreeNumber);
        Assert.Equal(2, series.FirstFreeExecution(1));
        Assert.Equal(new[] { 1, 3 }, series.Issued.Select(number => number.Number));
        Assert.Equal(new[] { 1, 3 }, series.Issued[0].Executions);
        Assert.Equal(2, before.GetSeries("ДЕЖЗ", "301121").FirstFreeNumber);
        Assert.Equal(1, before.GetSeries("АБВГ", "999999").FirstFreeNumber);

        var result = await _service.RegisterIndexedAsync(Path, _input, DateTimeOffset.Now);
        Assert.Equal("АБВГ.301121.002", result.Designation);
        Assert.Equal(6, result.Journal.RowCount);
        Assert.Equal(4, result.Journal.GetSeries("АБВГ", "301121").FirstFreeNumber);
        Assert.Equal(2, series.FirstFreeNumber);
        Assert.Equal(5, before.RowCount);
    }

    [Fact]
    public async Task Fresh_file_is_rechecked_when_another_instance_has_taken_the_previewed_number()
    {
        var preview = await _service.LoadIndexAsync(Path);
        await new CsvJournal().RegisterIndexedAsync(Path, _input, DateTimeOffset.Now);
        var result = await _service.RegisterIndexedAsync(Path, _input, DateTimeOffset.Now);
        Assert.Equal(2, preview.GetSeries("АБВГ", "301121").FirstFreeNumber);
        Assert.Equal("АБВГ.301121.004", result.Designation);
        Assert.Equal(7, result.Journal.RowCount);
    }

    [Fact]
    public async Task Streaming_progress_finishes_with_the_actual_row_count()
    {
        var reports = new List<JournalProgress>();
        var index = await _service.LoadIndexAsync(Path, new InlineProgress(reports.Add));
        Assert.Equal(0, reports[0].Percent);
        Assert.Equal(100, reports[^1].Percent);
        Assert.Equal(index.RowCount, reports[^1].RowsProcessed);
        var result = await _service.RegisterIndexedAsync(Path, _input, DateTimeOffset.Now, new InlineProgress(reports.Add));
        Assert.Contains(reports, report => report.Stage == "Повторная проверка и подготовка CSV");
        Assert.Contains(reports, report => report.Stage == "Проверка изменений исходного файла");
        Assert.Equal("Сохранено", reports[^1].Stage);
        Assert.Equal(result.Journal.RowCount, reports[^1].RowsProcessed);
    }

    [Fact]
    public async Task Cancellation_after_preparing_the_replacement_preserves_the_original()
    {
        var original = File.ReadAllBytes(Path);
        using var cancellation = new CancellationTokenSource();
        var progress = new InlineProgress(report =>
        {
            if (report.Stage == "Повторная проверка и подготовка CSV" && report.Percent == 100)
                cancellation.Cancel();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _service.RegisterIndexedAsync(Path, _input, DateTimeOffset.Now, progress, cancellation.Token));
        Assert.Equal(original, File.ReadAllBytes(Path));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public async Task Windows_1251_retry_preserves_rows_and_writes_utf8_once()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        File.WriteAllText(Path, File.ReadAllText(Path), Encoding.GetEncoding(1251));
        var before = _service.Read(Path);
        Assert.Equal(5, (await _service.LoadIndexAsync(Path)).RowCount);
        await _service.RegisterIndexedAsync(Path, _input, DateTimeOffset.Now);
        var after = _service.Read(Path);
        Assert.Equal(6, after.Rows.Count);
        for (var row = 0; row < before.Rows.Count; row++) Assert.Equal(before.Rows[row], after.Rows[row]);
        Assert.Equal(new byte[] { 0xef, 0xbb, 0xbf }, File.ReadAllBytes(Path)[..3]);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private sealed class InlineProgress(Action<JournalProgress> report) : IProgress<JournalProgress>
    {
        public void Report(JournalProgress value) => report(value);
    }
}
