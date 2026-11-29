using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DocRegistry;

/// <summary>Проверка настоящего Windows EXE в CI без открытия окна.</summary>
internal static class PortableProbe
{
    internal static void Write(string destination)
    {
        using var bitmap = new SkiaSharp.SKBitmap(1, 1);
        var runtimeNames = new[] { "coreclr.dll", "clrjit.dll", "hostpolicy.dll", "libcoreclr.so", "libclrjit.so", "libSkiaSharp.dll", "libSkiaSharp.so" };
        var modules = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
            .Where(module => runtimeNames.Contains(module.ModuleName, StringComparer.OrdinalIgnoreCase))
            .Select(module => module.FileName).ToArray();
        File.WriteAllText(destination, JsonSerializer.Serialize(new
        {
            DataDirectory = ApplicationPaths.DataDirectory,
            TemporaryDirectory = Path.GetTempPath(),
            BundleDirectory = Environment.GetEnvironmentVariable("DOTNET_BUNDLE_EXTRACT_BASE_DIR"),
            RuntimeDirectory = RuntimeEnvironment.GetRuntimeDirectory(),
            RuntimeModules = modules,
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
