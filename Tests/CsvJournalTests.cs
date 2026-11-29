using System.Text;
using DocRegistry.Core;

namespace DocRegistry.Tests;

public sealed class CsvJournalTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "docregistry-test-" + Guid.NewGuid().ToString("N"));
    private readonly CsvJournal _journal = new();
    private readonly DateTimeOffset _now = new(2026, 11, 29, 12, 30, 0, TimeSpan.FromHours(3));

    public CsvJournalTests() => Directory.CreateDirectory(_directory);

    private string JournalPath => Path.Combine(_directory, "журнал.csv");

    private static RegistrationInput Input => new("АБВГ", "301121", "Новый документ", "Проект", "Иванов Иван Иванович");

    private string CopyFixture()
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "bot-export.csv"), JournalPath);
        return JournalPath;
    }

    [Fact]
    public async Task Bot_export_is_preserved_and_a_gap_is_filled()
    {
        var path = CopyFixture();
        var before = _journal.Read(path);
        var result = await _journal.RegisterAsync(path, Input with
        {
            Division = "Отдел разработки",
            Accounting = "Учтено; архив",
            Summary = "Первая строка\nВторая \"строка\"",
        }, _now);

        Assert.Equal("АБВГ.301121.002", result.Designation);
        var after = _journal.Read(path);
        Assert.Equal(before.Rows.Count + 1, after.Rows.Count);
        for (var index = 0; index < before.Rows.Count; index++) Assert.Equal(before.Rows[index], after.Rows[index]);
        Assert.Equal(new[]
        {
            "Новый документ", "АБВГ.301121.002", "Проект", "29.11.2026 12:30", "Иванов Иван Иванович",
            "Отдел разработки", "Зарегистрирован", "Учтено; архив", "", "Первая строка\nВторая \"строка\"",
        }, after.Rows[^1]);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var header = Encoding.UTF8.GetString(bytes).Split("\r\n")[0].TrimStart('\uFEFF');
        Assert.Equal("Наименование;Обозначение;Проект;Дата регистрации;ФИО регистрирующего;Подразделение регистрирующего;Актуальность;Отметка учета;Примечание первичное;Примечание краткая характеристика", header);
        Assert.EndsWith("\r\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Canceled_document_keeps_its_number()
    {
        var path = CopyFixture();
        var result = await _journal.RegisterAsync(path, Input with { Org = "ДЕЖЗ" }, _now);
        Assert.Equal("ДЕЖЗ.301121.002", result.Designation);
        Assert.Contains(result.Journal.Rows, row => row[1] == "ДЕЖЗ.301121.001" && row[6] == "Аннулирован");
    }

    [Fact]
    public async Task Execution_uses_first_free_suffix_and_reserves_the_base_number()
    {
        var path = CopyFixture();
        var result = await _journal.RegisterAsync(path, Input with { BaseNumber = 1 }, _now);
        Assert.Equal("АБВГ.301121.001-02", result.Designation);
    }

    [Fact]
    public async Task Two_stale_previews_get_distinct_numbers()
    {
        var path = CopyFixture();
        var preview = _journal.Read(path);
        Assert.Equal(2, Designation.FirstFree(preview.Designations, "АБВГ", "301121"));
        await _journal.RegisterAsync(path, Input, _now);
        var result = await _journal.RegisterAsync(path, Input, _now);
        Assert.Equal("АБВГ.301121.004", result.Designation);
    }

    [Fact]
    public async Task Concurrent_registrations_preserve_every_row_and_assign_unique_numbers()
    {
        var path = CopyFixture();
        var count = _journal.Read(path).Rows.Count;
        var tasks = Enumerable.Range(0, 8)
            .Select(index => new CsvJournal().RegisterAsync(path, Input with { Name = $"Документ {index}" }, _now));
        var results = await Task.WhenAll(tasks);
        Assert.Equal(8, results.Select(result => result.Designation).Distinct().Count());
        var after = _journal.Read(path);
        Assert.Equal(count + 8, after.Rows.Count);
        Assert.Equal(count + 8, after.Rows.Select(row => row[1]).Distinct().Count());
    }

    [Fact]
    public async Task Cancellation_during_lock_wait_leaves_file_intact()
    {
        var path = CopyFixture();
        var original = File.ReadAllBytes(path);
        using var fileLock = new FileStream(path + ".lock", FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _journal.RegisterAsync(path, Input, _now, cancellation.Token));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task Invalid_input_does_not_change_journal()
    {
        var path = CopyFixture();
        var original = File.ReadAllBytes(path);
        await Assert.ThrowsAsync<JournalException>(() => _journal.RegisterAsync(path, Input with { Project = "" }, _now));
        await Assert.ThrowsAsync<JournalException>(() => _journal.RegisterAsync(path, Input with { Fio = "Иванов И.И." }, _now));
        await Assert.ThrowsAsync<JournalException>(() => _journal.RegisterAsync(path, Input with { BaseNumber = 10 }, _now));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void Invalid_header_and_duplicate_designation_are_rejected()
    {
        var path = CopyFixture();
        var data = File.ReadAllText(path);
        File.WriteAllText(path, data.Replace("Подразделение регистрирующего", "Отдел"));
        Assert.Contains("Подразделение регистрирующего", Assert.Throws<JournalException>(() => _journal.Read(path)).Message);
        File.WriteAllText(path, data.Replace("АБВГ.301121.003", "АБВГ.301121.001"));
        Assert.Contains("повторяется", Assert.Throws<JournalException>(() => _journal.Read(path)).Message);
    }

    [Fact]
    public async Task Empty_export_can_receive_first_document()
    {
        File.WriteAllText(JournalPath, string.Join(';', JournalSchema.Columns) + "\r\n", new UTF8Encoding(true));
        var result = await _journal.RegisterAsync(JournalPath, Input, _now);
        Assert.Equal("АБВГ.301121.001", result.Designation);
        Assert.Single(result.Journal.Rows);
    }

    [Fact]
    public async Task Embedded_crlf_and_surrounding_spaces_are_preserved()
    {
        var path = CopyFixture();
        var data = File.ReadAllText(path).Replace("Две строки\nс кавычками", "Две строки\r\nс кавычками")
            .Replace("Корпус 3;", "  Корпус 3  ;");
        File.WriteAllText(path, data, new UTF8Encoding(true));
        var before = _journal.Read(path);
        Assert.Equal("Две строки\r\nс кавычками \"пример\"", before.Rows[0][9]);
        Assert.Equal("  Корпус 3  ", before.Rows[1][0]);
        await _journal.RegisterAsync(path, Input, _now);
        var after = _journal.Read(path);
        for (var index = 0; index < before.Rows.Count; index++) Assert.Equal(before.Rows[index], after.Rows[index]);
    }

    [Fact]
    public async Task Reordered_columns_are_read_by_name_and_saved_in_bot_order()
    {
        var path = CopyFixture();
        var rows = _journal.Read(path).Rows;
        var writer = new StringBuilder();
        writer.AppendLine(string.Join(';', JournalSchema.Columns.Reverse()));
        // Однострочная запись без разделителей в значениях, с обратным порядком столбцов.
        writer.AppendLine(string.Join(';', rows[1].Reverse()));
        File.WriteAllText(path, writer.ToString());
        Assert.Equal(rows[1], Assert.Single(_journal.Read(path).Rows));
        var result = await _journal.RegisterAsync(path, Input, _now);
        Assert.Equal("АБВГ.301121.001", result.Designation);
        Assert.StartsWith(string.Join(';', JournalSchema.Columns), File.ReadAllText(path));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
