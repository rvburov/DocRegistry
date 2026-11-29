using System.Collections;

namespace DocRegistry.Core;

/// <summary>Занятые номера в памяти. Тексты остальных столбцов остаются в CSV.</summary>
public sealed class JournalIndex
{
    private readonly IReadOnlyDictionary<string, SeriesNumbers> _series;

    internal JournalIndex(string path, long rowCount, IReadOnlyDictionary<string, SeriesNumbers> series)
    {
        Path = path;
        RowCount = rowCount;
        _series = series;
    }

    public string Path { get; }
    public long RowCount { get; }
    public int SeriesCount => _series.Count;

    public SeriesNumbers GetSeries(string org, string eskd) =>
        _series.GetValueOrDefault(Designation.Prefix(JournalSchema.NormalizeDesignation(org), eskd.Trim()))
        ?? SeriesNumbers.Empty;
}

public sealed class SeriesNumbers
{
    internal static readonly SeriesNumbers Empty = new(new BitArray(1000), new Dictionary<int, BitArray>());
    private readonly BitArray _numbers;
    private readonly IReadOnlyDictionary<int, BitArray> _executions;
    private readonly Lazy<IReadOnlyList<IssuedNumber>> _issued;

    internal SeriesNumbers(BitArray numbers, IReadOnlyDictionary<int, BitArray> executions)
    {
        _numbers = numbers;
        _executions = executions;
        FirstFreeNumber = FirstFree(numbers, Designation.MaxNumber);
        _issued = new Lazy<IReadOnlyList<IssuedNumber>>(BuildIssued);
    }

    public int? FirstFreeNumber { get; }
    public IReadOnlyList<IssuedNumber> Issued => _issued.Value;

    public bool Contains(int number) => number is >= 1 and <= 999 && _numbers[number];

    public int? FirstFreeExecution(int number) => _executions.TryGetValue(number, out var executions)
        ? FirstFree(executions, Designation.MaxExecution) : Designation.MinExecution;

    private IReadOnlyList<IssuedNumber> BuildIssued()
    {
        var issued = new List<IssuedNumber>();
        for (var number = 1; number <= Designation.MaxNumber; number++)
        {
            if (!_numbers[number]) continue;
            var executions = new List<int>();
            if (_executions.TryGetValue(number, out var taken))
                for (var execution = 1; execution <= Designation.MaxExecution; execution++)
                    if (taken[execution]) executions.Add(execution);
            issued.Add(new IssuedNumber(number, executions.AsReadOnly()));
        }
        return issued.AsReadOnly();
    }

    private static int? FirstFree(BitArray taken, int maximum)
    {
        for (var number = 1; number <= maximum; number++)
            if (!taken[number]) return number;
        return null;
    }
}

internal sealed class JournalIndexBuilder
{
    private readonly Dictionary<string, (BitArray Numbers, Dictionary<int, BitArray> Executions)> _series = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    public long RowCount { get; private set; }

    public void Add(string[] row, long line)
    {
        var key = JournalSchema.NormalizeDesignation(row[1]);
        if (key.Length == 0) throw new JournalException($"Строка {line}. Не заполнено обозначение.");
        if (!_seen.Add(key)) throw new JournalException($"Строка {line}. Обозначение «{row[1]}» повторяется.");
        if (row[6] != JournalSchema.Registered && row[6] != JournalSchema.Canceled)
            throw new JournalException($"Строка {line}. Актуальность должна быть «Зарегистрирован» или «Аннулирован».");
        RowCount++;

        // Для нумерации нужна серия канонического вида. Остальные исторические строки сохраняются.
        if (key.Length < 15 || key[4] != '.' || key[11] != '.') return;
        var org = key[..4];
        var eskd = key.Substring(5, 6);
        if (!EskdCatalog.IsFullCode(eskd) || Designation.ParseInSeries(key, org, eskd) is not { } parsed) return;
        var prefix = key[..12];
        if (!_series.TryGetValue(prefix, out var series))
        {
            series = (new BitArray(1000), new Dictionary<int, BitArray>());
            _series.Add(prefix, series);
        }
        series.Numbers[parsed.Number] = true;
        if (parsed.Execution is not { } execution) return;
        if (!series.Executions.TryGetValue(parsed.Number, out var executions))
        {
            executions = new BitArray(100);
            series.Executions.Add(parsed.Number, executions);
        }
        executions[execution] = true;
    }

    public JournalIndex Build(string path) => new(path, RowCount,
        _series.ToDictionary(pair => pair.Key,
            pair => new SeriesNumbers(pair.Value.Numbers, pair.Value.Executions), StringComparer.Ordinal));
}

public sealed record IndexedRegistrationResult(string Designation, JournalIndex Journal);

public sealed record JournalProgress(string Stage, int? Percent, long RowsProcessed);
