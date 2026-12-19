using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

public sealed class AppConfig
{
    public bool StartWithWindows { get; set; }
    public ObservableCollection<PinnedApp> Apps { get; set; } = [];
}

public sealed class PinnedApp : INotifyPropertyChanged
{
    private string _name = "";
    private string _path = "";
    private string _arguments = "";
    private string _workingDirectory = "";
    private bool _runAsAdmin = true;
    private ImageSource? _icon;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public string Path
    {
        get => _path;
        set => Set(ref _path, value);
    }

    public string Arguments
    {
        get => _arguments;
        set => Set(ref _arguments, value);
    }

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set => Set(ref _workingDirectory, value);
    }

    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set => Set(ref _runAsAdmin, value);
    }

    [JsonIgnore]
    public ImageSource? Icon
    {
        get => _icon;
        set => Set(ref _icon, value);
    }

    public void RefreshIcon() => Icon = Icons.Preview(Path);

    public event PropertyChangedEventHandler? PropertyChanged;

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

public static class Store
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string FilePath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EasyLauncher",
        "config.json");

    static string LegacyPath => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Launcher",
        "config.json");

    public static AppConfig Load()
    {
        try
        {
            var path = File.Exists(FilePath) ? FilePath : LegacyPath;
            if (!File.Exists(path))
                return new AppConfig();
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Json) ?? new AppConfig();
            if (path == LegacyPath)
                Save(config);
            return config;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppConfig();
        }
    }

    public static void Save(AppConfig config)
    {
        var dir = System.IO.Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(dir);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(config, Json));
        File.Move(temp, FilePath, overwrite: true);
    }
}
