namespace DocRegistry;

public static class ApplicationPaths
{
    public static string DataDirectory => ResolveDataDirectory(AppContext.BaseDirectory,
        Environment.GetEnvironmentVariable("DOCREGISTRY_DATA_DIRECTORY"));

    public static string ResolveDataDirectory(string applicationDirectory, string? configuredDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configuredDirectory)) return Path.GetFullPath(configuredDirectory);
        // Как в SmartBase: ищем корень по проекту, а не по числу уровней bin/obj.
        for (var directory = new DirectoryInfo(applicationDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "DocRegistry.csproj")))
                return Path.Combine(directory.FullName, ".localdata");
        return Path.Combine(applicationDirectory, ".localdata");
    }
}
