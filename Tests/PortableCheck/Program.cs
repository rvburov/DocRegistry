using System.Diagnostics;
using System.Text.Json;

if (args.Length != 1) throw new ArgumentException("Укажите готовую программу.");
var project = new DirectoryInfo(AppContext.BaseDirectory);
while (project is not null && !File.Exists(Path.Combine(project.FullName, "DocRegistry.csproj"))) project = project.Parent;
if (project is null) throw new InvalidOperationException("Не найден корень проекта.");
var testRoot = Path.Combine(project.FullName, "artifacts", "portable-check", Guid.NewGuid().ToString("N"));
var programDirectory = Path.Combine(testRoot, "Программа с пробелами");
var foreignDirectory = Path.Combine(testRoot, "Другая рабочая папка");
Directory.CreateDirectory(programDirectory);
Directory.CreateDirectory(foreignDirectory);
var executable = Path.Combine(programDirectory, "DocRegistry.exe");
File.Copy(Path.GetFullPath(args[0]), executable);
if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
var reportPath = Path.Combine(programDirectory, "paths.json");
var forbidden = Path.Combine(testRoot, "forbidden-profile");
var data = Path.Combine(programDirectory, ".localdata");

await Launch();
Validate();
var payload = Directory.GetFiles(Path.Combine(data, "application"), "DocRegistry.Application.exe", SearchOption.AllDirectories).Single();
var originalWrite = File.GetLastWriteTimeUtc(payload);
await Launch();
Validate();
if (originalWrite != File.GetLastWriteTimeUtc(payload)) throw new Exception("Повторный запуск перезаписал кеш программы.");
if (OperatingSystem.IsWindows()) await CheckWindow();
Console.WriteLine("Переносимый запуск проверен. Настройки, временная папка, распакованная .NET и ее загруженные библиотеки находятся рядом с EXE. Повторный запуск использует готовый кеш.");
Directory.Delete(testRoot, recursive: true);

async Task Launch()
{
    var start = new ProcessStartInfo(executable) { WorkingDirectory = foreignDirectory, UseShellExecute = false };
    start.ArgumentList.Add("--verify-portable-paths");
    start.ArgumentList.Add(reportPath);
    foreach (var key in new[] { "TEMP", "TMP", "TMPDIR", "DOTNET_BUNDLE_EXTRACT_BASE_DIR", "DOCREGISTRY_DATA_DIRECTORY", "XDG_CACHE_HOME" })
        start.Environment[key] = forbidden;
    start.Environment["DOCREGISTRY_NO_ERROR_DIALOG"] = "1";
    using var process = Process.Start(start) ?? throw new Exception("Не удалось запустить переносимую программу.");
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(90));
    try { await process.WaitForExitAsync(cancellation.Token); }
    catch { process.Kill(entireProcessTree: true); throw; }
    if (process.ExitCode != 0) throw new Exception($"Программа завершилась с кодом {process.ExitCode}.");
}

void Validate()
{
    using var document = JsonDocument.Parse(File.ReadAllText(reportPath));
    var root = document.RootElement;
    foreach (var name in new[] { "DataDirectory", "TemporaryDirectory", "BundleDirectory", "RuntimeDirectory" })
        CheckLocal(root.GetProperty(name).GetString() ?? "", name);
    var modules = root.GetProperty("RuntimeModules").EnumerateArray().ToArray();
    if (modules.Length == 0) throw new Exception("Не найдены загруженные библиотеки .NET.");
    foreach (var module in modules) CheckLocal(module.GetString() ?? "", "Загруженная библиотека");
    if (Directory.EnumerateFileSystemEntries(foreignDirectory).Any()) throw new Exception("Появились файлы в рабочей папке вызывающего процесса.");
    if (Directory.Exists(forbidden)) throw new Exception("Использован унаследованный внешний путь.");
    var libraryName = OperatingSystem.IsWindows() ? "libSkiaSharp.dll" : "libSkiaSharp.so";
    if (!Directory.EnumerateFiles(data, libraryName, SearchOption.AllDirectories).Any()) throw new Exception("Не подтверждена локальная распаковка встроенных библиотек.");
}

void CheckLocal(string value, string name)
{
    var path = CanonicalPath(value);
    var expected = CanonicalPath(data);
    var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (!path.Equals(expected, comparison) && !path.StartsWith(expected + Path.DirectorySeparatorChar, comparison))
        throw new Exception($"{name} находится вне папки переносимой программы — {path}");
}

async Task CheckWindow()
{
    // ShellExecute воспроизводит запуск готового EXE из Проводника.
    var start = new ProcessStartInfo(executable) { WorkingDirectory = foreignDirectory, UseShellExecute = true };
    using var launcher = Process.Start(start) ?? throw new Exception("Не удалось запустить окно.");
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    try
    {
        while (true)
        {
            cancellation.Token.ThrowIfCancellationRequested();
            if (launcher.HasExited) throw new Exception("Программа завершилась до открытия окна.");
            foreach (var child in Process.GetProcessesByName("DocRegistry.Application"))
            {
                using (child)
                {
                    if (child.MainWindowHandle == IntPtr.Zero || child.MainModule?.FileName is not { } childPath ||
                        !CanonicalPath(childPath).Equals(CanonicalPath(payload), StringComparison.OrdinalIgnoreCase)) continue;
                    if (child.MainWindowTitle != "Регистрация КД") throw new Exception("Неожиданный заголовок окна.");
                    if (!child.CloseMainWindow()) throw new Exception("Окно не приняло команду закрытия.");
                    await launcher.WaitForExitAsync(cancellation.Token);
                    if (launcher.ExitCode != 0) throw new Exception("Ошибка при закрытии окна.");
                    if (!File.Exists(Path.Combine(data, "settings.json"))) throw new Exception("Окно не сохранило локальные настройки.");
                    return;
                }
            }
            await Task.Delay(100, cancellation.Token);
        }
    }
    catch
    {
        if (!launcher.HasExited) launcher.Kill(entireProcessTree: true);
        throw;
    }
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
