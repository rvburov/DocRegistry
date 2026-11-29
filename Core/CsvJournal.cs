using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace DocRegistry.Core;

public sealed record JournalSnapshot(string Path, IReadOnlyList<string[]> Rows)
{
    public IReadOnlyList<string> Designations =>
        Rows.Select(row => JournalSchema.NormalizeDesignation(row[1])).ToArray();
}

/// <summary>Потоковая проверка CSV, индекс номеров и атомарная регистрация под блокировкой.</summary>
public sealed class CsvJournal
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    // Полные строки нужны существующим программным вызовам. Окно использует компактный LoadIndexAsync.
    public JournalSnapshot Read(string path)
    {
        var fullPath = FullPath(path);
        var scanned = Scan(fullPath, includeRows: true, null, null, CancellationToken.None);
        return new JournalSnapshot(fullPath, scanned.Rows!);
    }

    public Task<JournalIndex> LoadIndexAsync(string path, IProgress<JournalProgress>? progress = null,
        CancellationToken cancellationToken = default) => Task.Run(() =>
    {
        var fullPath = FullPath(path);
        return Scan(fullPath, includeRows: false, null, progress, cancellationToken).Index.Build(fullPath);
    }, cancellationToken);

    public async Task<RegistrationResult> RegisterAsync(string path, RegistrationInput request,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var result = await RegisterCoreAsync(path, request, now, includeRows: true, null, cancellationToken).ConfigureAwait(false);
        return new RegistrationResult(result.Designation, new JournalSnapshot(result.Index.Path, result.Rows!));
    }

    public async Task<IndexedRegistrationResult> RegisterIndexedAsync(string path, RegistrationInput request,
        DateTimeOffset now, IProgress<JournalProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var result = await RegisterCoreAsync(path, request, now, includeRows: false, progress, cancellationToken).ConfigureAwait(false);
        return new IndexedRegistrationResult(result.Designation, result.Index);
    }

    private async Task<WriteResult> RegisterCoreAsync(string path, RegistrationInput request, DateTimeOffset now,
        bool includeRows, IProgress<JournalProgress>? progress, CancellationToken cancellationToken)
    {
        var input = request.Validated();
        var fullPath = FullPath(path);
        progress?.Report(new JournalProgress("Ожидание освобождения журнала", null, 0));
        using var journalLock = await AcquireLockAsync(fullPath, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => RegisterLocked(fullPath, input, now, includeRows, progress, cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    private WriteResult RegisterLocked(string path, RegistrationInput input, DateTimeOffset now,
        bool includeRows, IProgress<JournalProgress>? progress, CancellationToken cancellationToken)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            // Старые строки проверяются и переносятся в новый файл за один проход.
            var scanned = Scan(path, includeRows, temporary, progress, cancellationToken);
            var current = scanned.Index.Build(path);
            var designation = NextDesignation(current.GetSeries(input.Org, input.Eskd), input);
            var row = input.ToRow(designation, now);
            scanned.Index.Add(row, scanned.Index.RowCount + 2);
            scanned.Rows?.Add(row);
            using (var stream = new FileStream(temporary, FileMode.Append, FileAccess.Write, FileShare.None))
            {
                using (var writer = new StreamWriter(stream, Utf8, leaveOpen: true))
                {
                    writer.NewLine = "\r\n";
                    WriteRecord(writer, row);
                }
                stream.Flush(flushToDisk: true);
            }
            var fingerprint = ReadFingerprint(path, progress, scanned.Index.RowCount, cancellationToken);
            if (!fingerprint.AsSpan().SequenceEqual(scanned.Fingerprint))
                throw new JournalException("CSV изменился во время регистрации. Повторите регистрацию по свежему журналу.");
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new JournalProgress("Сохранение журнала", null, scanned.Index.RowCount));
            var index = scanned.Index.Build(path);
            File.Move(temporary, path, overwrite: true);
            progress?.Report(new JournalProgress("Сохранено", 100, index.RowCount));
            return new WriteResult(designation, index, scanned.Rows);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static string NextDesignation(SeriesNumbers series, RegistrationInput input)
    {
        if (input.BaseNumber is { } number)
        {
            if (!series.Contains(number))
                throw new JournalException("Выбранный документ отсутствует в журнале. Загрузите CSV заново.");
            var execution = series.FirstFreeExecution(number)
                ?? throw new JournalException("У выбранного документа заняты все исполнения 01–99.");
            return Designation.FormatExecution(input.Org, input.Eskd, number, execution);
        }
        var free = series.FirstFreeNumber ?? throw new JournalException("В серии заняты все номера 001–999.");
        return Designation.Format(input.Org, input.Eskd, free);
    }

    private static ScanResult Scan(string path, bool includeRows, string? outputPath,
        IProgress<JournalProgress>? progress, CancellationToken cancellationToken)
    {
        try
        {
            return ScanAttempt(path, includeRows, outputPath, Utf8, progress, cancellationToken);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return ScanAttempt(path, includeRows, outputPath, Encoding.GetEncoding(1251), progress, cancellationToken);
        }
    }

    private static ScanResult ScanAttempt(string path, bool includeRows, string? outputPath, Encoding encoding,
        IProgress<JournalProgress>? progress, CancellationToken cancellationToken)
    {
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.SequentialScan);
        using var hashing = new HashingReadStream(source);
        using var parser = new TextFieldParser(hashing, encoding, detectEncoding: true, leaveOpen: true);
        using var output = outputPath is null ? null : new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
        using var writer = output is null ? null : new StreamWriter(output, Utf8, 65536, leaveOpen: true);
        if (writer is not null)
        {
            writer.NewLine = "\r\n";
            WriteRecord(writer, JournalSchema.Columns);
        }
        var stage = outputPath is null ? "Чтение журнала и подготовка номеров" : "Повторная проверка и подготовка CSV";
        var reporting = new ProgressReporter(progress, stage);
        var index = new JournalIndexBuilder();
        var rows = includeRows ? new List<string[]>() : null;
        parser.SetDelimiters(";");
        parser.HasFieldsEnclosedInQuotes = true;
        parser.TrimWhiteSpace = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parser.EndOfData) throw new JournalException("Файл CSV пуст. Выберите выгрузку журнала из бота.");
            var header = parser.ReadFields()!;
            var mapping = HeaderMapping(header);
            while (!parser.EndOfData)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = parser.LineNumber;
                var fields = parser.ReadFields()!;
                if (fields.All(string.IsNullOrWhiteSpace)) continue;
                if (fields.Length != header.Length)
                    throw new JournalException($"Строка {line}. Ожидается десять значений CSV.");
                var row = new string[mapping.Length];
                for (var column = 0; column < mapping.Length; column++) row[column] = fields[mapping[column]];
                index.Add(row, line);
                rows?.Add(row);
                if (writer is not null) WriteRecord(writer, row);
                reporting.Report(source.Position, source.Length, index.RowCount);
            }
            cancellationToken.ThrowIfCancellationRequested();
            writer?.Flush();
            reporting.Complete(index.RowCount);
            return new ScanResult(index, rows, hashing.FinishHash());
        }
        catch (MalformedLineException error)
        {
            throw new JournalException($"Ошибка CSV в строке {error.LineNumber}. Проверьте кавычки и разделители.");
        }
    }

    private static byte[] ReadFingerprint(string path, IProgress<JournalProgress>? progress, long rows,
        CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 65536, FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var reporting = new ProgressReporter(progress, "Проверка изменений исходного файла");
        var buffer = new byte[65536];
        int read;
        while ((read = stream.Read(buffer)) != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer.AsSpan(0, read));
            reporting.Report(stream.Position, stream.Length, rows);
        }
        reporting.Complete(rows);
        return hash.GetHashAndReset();
    }

    private static int[] HeaderMapping(string[] header)
    {
        var mapping = new List<int>();
        foreach (var name in JournalSchema.Columns)
        {
            var matches = Enumerable.Range(0, header.Length)
                .Where(index => string.Equals(header[index].Trim(), name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 0) throw new JournalException($"В CSV отсутствует столбец «{name}».");
            if (matches.Length > 1) throw new JournalException($"В CSV повторяется столбец «{name}».");
            mapping.Add(matches[0]);
        }
        if (header.Length != JournalSchema.Columns.Count)
            throw new JournalException("Выберите CSV журнала с десятью столбцами из выгрузки бота.");
        return mapping.ToArray();
    }

    private static void WriteRecord(TextWriter writer, IEnumerable<string> fields) =>
        writer.WriteLine(string.Join(';', fields.Select(field => field.IndexOfAny([';', '"', '\r', '\n']) >= 0
            ? "\"" + field.Replace("\"", "\"\"") + "\"" : field)));

    private static async Task<FileStream> AcquireLockAsync(string path, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (watch.Elapsed < TimeSpan.FromMinutes(5))
            {
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string FullPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new JournalException("Выберите файл журнала CSV.");
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new JournalException("Выберите файл с расширением .csv.");
        return Path.GetFullPath(path);
    }

    private sealed record ScanResult(JournalIndexBuilder Index, List<string[]>? Rows, byte[] Fingerprint);
    private sealed record WriteResult(string Designation, JournalIndex Index, List<string[]>? Rows);

    private sealed class ProgressReporter
    {
        private readonly IProgress<JournalProgress>? _progress;
        private readonly string _stage;
        private readonly Stopwatch _watch = Stopwatch.StartNew();

        public ProgressReporter(IProgress<JournalProgress>? progress, string stage)
        {
            _progress = progress;
            _stage = stage;
            progress?.Report(new JournalProgress(stage, 0, 0));
        }

        public void Report(long position, long total, long rows)
        {
            if (_progress is null || _watch.ElapsedMilliseconds < 100) return;
            _watch.Restart();
            var percent = total == 0 ? 0 : (int)Math.Min(99, position * 100 / total);
            _progress.Report(new JournalProgress(_stage, percent, rows));
        }

        public void Complete(long rows) => _progress?.Report(new JournalProgress(_stage, 100, rows));
    }
}
