namespace DocRegistry.Tests;

public sealed class ApplicationPathsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "docregistry-paths-" + Guid.NewGuid().ToString("N"));

    public ApplicationPathsTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void Project_output_uses_local_data_independently_of_output_depth()
    {
        File.WriteAllText(Path.Combine(_directory, "DocRegistry.csproj"), "<Project />");
        var output = Path.Combine(_directory, "artifacts", "bin", "DocRegistry", "release");
        var profile = Path.Combine(_directory, "profile");
        Assert.Equal(Path.Combine(_directory, ".localdata"), ApplicationPaths.ResolveDataDirectory(output, null));
        Assert.False(Directory.Exists(profile));
    }

    [Fact]
    public void Launcher_directory_takes_precedence_and_settings_stay_inside_it()
    {
        var localData = Path.Combine(_directory, "project with spaces", ".localdata");
        var profile = Path.Combine(_directory, "profile");
        var actual = ApplicationPaths.ResolveDataDirectory(Path.Combine(_directory, "output"), localData);
        var store = new UserSettingsStore(Path.Combine(actual, "settings.json"));
        var expected = new UserSettings("Журнал.csv", "АБВГ", "Иванов Иван Иванович", "Отдел");
        Assert.Null(store.Save(expected));
        Assert.Equal(expected, store.Load());
        Assert.True(File.Exists(Path.Combine(localData, "settings.json")));
        Assert.False(Directory.Exists(profile));
        Assert.Empty(Directory.GetFiles(localData, "*.tmp"));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Copied_program_uses_its_own_directory()
    {
        // Только вычисление пути, каталог вне проекта не создается.
        var portable = Path.Combine(Path.GetPathRoot(_directory)!, "docregistry-portable-" + Guid.NewGuid().ToString("N"));
        Assert.Equal(Path.Combine(portable, ".localdata"), ApplicationPaths.ResolveDataDirectory(portable, null));
    }
}
