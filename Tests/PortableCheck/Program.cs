using System.Diagnostics;
using System.Text.Json;

if (args.Length != 1) throw new ArgumentException("Укажите готовую программу.");
var project = new DirectoryInfo(AppContext.BaseDirectory);
while (project is not null && !File.Exists(Path.Combine(project.FullName, "DocRegistry.csproj"))) project = project.Parent;
if (project is null) throw new InvalidOperationException("Не найден корень проекта.");
var testRoot = Path.Combine(project.FullName, "artifacts", "portable-check", Guid.NewGuid().ToString("N"));
var programDirectory = Path.Combine(testRoot, "Программа с пробелами");
var foreignDirectory = Path.Combine(testRoot, "Другая рабочая папка");
var temporaryDirectory = Path.Combine(testRoot, "Временные файлы Windows");
var reportPath = Path.Combine(testRoot, "paths.json");
foreach (var directory in new[] { programDirectory, foreignDirectory, temporaryDirectory }) Directory.CreateDirectory(directory);
var executable = Path.Combine(programDirectory, "DocRegistry.exe");
File.Copy(Path.GetFullPath(args[0]), executable);
if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserExecute);

await LaunchProbe();
var first = ValidateProbe();
var firstWrite = first.ToDictionary(path => path, File.GetLastWriteTimeUtc);
await LaunchProbe();
var second = ValidateProbe();
foreach (var library in second)
    if (!firstWrite.TryGetValue(library, out var timestamp) || timestamp != File.GetLastWriteTimeUtc(library))
        throw new Exception("Повторный запуск изменил кеш встроенных библиотек.");
if (OperatingSystem.IsWindows())
{
    await CheckWindow();
    await CheckWindow();
}
CheckProgramDirectory();
Console.WriteLine("Один EXE проверен. Библиотеки загружены из временной папки, повторный запуск использует кеш. Рядом с EXE и в рабочей папке пользовательские файлы и настройки не созданы.");
Directory.Delete(testRoot, recursive: true);

async Task LaunchProbe()
{
    var start = new ProcessStartInfo(executable)
    {
        WorkingDirectory = foreignDirectory,
        UseShellExecute = false,
        RedirectStandardError = true,
    };
    start.ArgumentList.Add("--verify-portable-paths");
    start.ArgumentList.Add(reportPath);
    ConfigureTemporaryPaths((name, value) =>
    {
        if (value is null) start.Environment.Remove(name);
        else start.Environment[name] = value;
    });
    using var process = Process.Start(start) ?? throw new Exception("Не удалось запустить программу.");
    var errors = process.StandardError.ReadToEndAsync();
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    try { await process.WaitForExitAsync(cancellation.Token); }
    catch { process.Kill(entireProcessTree: true); throw; }
    if (process.ExitCode != 0) throw new Exception($"Программа завершилась с кодом {process.ExitCode}. {await errors}");
}

string[] ValidateProbe()
{
    using var document = JsonDocument.Parse(File.ReadAllText(reportPath));
    var root = document.RootElement;
    CheckWithin(root.GetProperty("TemporaryDirectory").GetString() ?? "", temporaryDirectory, "Временная папка");
    var modules = root.GetProperty("RuntimeModules").EnumerateArray().Select(module => module.GetString() ?? "").ToArray();
    if (modules.Length == 0) throw new Exception("Не найдены загруженные библиотеки.");
    foreach (var module in modules) CheckWithin(module, temporaryDirectory, "Загруженная библиотека");
    var libraryName = OperatingSystem.IsWindows() ? "libSkiaSharp.dll" : "libSkiaSharp.so";
    var graphics = modules.Where(path => string.Equals(Path.GetFileName(path), libraryName, StringComparison.OrdinalIgnoreCase)).ToArray();
    if (graphics.Length == 0 || graphics.Any(path => !File.Exists(path)))
        throw new Exception("Не подтверждена распаковка графической библиотеки во временную папку. Загруженные модули — " + string.Join(", ", modules));
    if (OperatingSystem.IsWindows() && root.GetProperty("BundleDirectory").ValueKind != JsonValueKind.Null)
        throw new Exception("Проверка должна использовать стандартную распаковку .NET без переопределения пути.");
    CheckProgramDirectory();
    return modules;
}

void CheckProgramDirectory()
{
    var files = Directory.EnumerateFileSystemEntries(programDirectory).ToArray();
    if (files.Length != 1 || !CanonicalPath(files[0]).Equals(CanonicalPath(executable), StringComparison.OrdinalIgnoreCase))
        throw new Exception("Программа создала дополнительные файлы или папки рядом с EXE.");
    if (Directory.EnumerateFileSystemEntries(foreignDirectory).Any())
        throw new Exception("Программа создала файлы в рабочей папке вызывающего процесса.");
}

void ConfigureTemporaryPaths(Action<string, string?> set)
{
    foreach (var name in new[] { "TEMP", "TMP", "TMPDIR" }) set(name, temporaryDirectory);
    set("DOCREGISTRY_DATA_DIRECTORY", null);
    set("DOTNET_DISABLE_GUI_ERRORS", "1");
    // В Windows проверяется стандартный %TEMP%\.net. Для стенда Linux путь
    // задается явно, чтобы тест не записывал кеш в HOME пользователя.
    set("DOTNET_BUNDLE_EXTRACT_BASE_DIR", OperatingSystem.IsWindows() ? null : Path.Combine(temporaryDirectory, ".net"));
}

async Task CheckWindow()
{
    // ShellExecute воспроизводит запуск готового EXE из Проводника.
    var names = new[] { "TEMP", "TMP", "TMPDIR", "DOTNET_BUNDLE_EXTRACT_BASE_DIR", "DOCREGISTRY_DATA_DIRECTORY", "DOTNET_DISABLE_GUI_ERRORS" };
    var inherited = names.ToDictionary(name => name, Environment.GetEnvironmentVariable);
    ConfigureTemporaryPaths((name, value) => Environment.SetEnvironmentVariable(name, value));
    try
    {
        var start = new ProcessStartInfo(executable) { WorkingDirectory = foreignDirectory, UseShellExecute = true };
        using var process = Process.Start(start) ?? throw new Exception("Не удалось открыть окно.");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                process.Refresh();
                if (process.HasExited) throw new Exception("Программа завершилась до открытия окна.");
                if (process.MainWindowHandle != IntPtr.Zero)
                {
                    if (process.MainWindowTitle != "Регистрация КД") throw new Exception("Неожиданный заголовок окна.");
                    if (!process.CloseMainWindow()) throw new Exception("Окно не приняло команду закрытия.");
                    await process.WaitForExitAsync(cancellation.Token);
                    if (process.ExitCode != 0) throw new Exception("Ошибка при закрытии окна.");
                    CheckProgramDirectory();
                    return;
                }
                await Task.Delay(100, cancellation.Token);
            }
        }
        catch
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
    }
    finally
    {
        foreach (var (name, value) in inherited) Environment.SetEnvironmentVariable(name, value);
    }
}

void CheckWithin(string value, string expectedDirectory, string name)
{
    var path = CanonicalPath(value);
    var expected = CanonicalPath(expectedDirectory);
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (!path.Equals(expected, comparison) && !path.StartsWith(expected + Path.DirectorySeparatorChar, comparison))
        throw new Exception($"{name} находится вне временной папки — {path}");
}

string CanonicalPath(string value)
{
    var path = Path.GetFullPath(value).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    if (OperatingSystem.IsWindows())
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path[4..];
    }
    return path;
}
