using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using DataLimiter.Models;

namespace DataLimiter.Services;

public class DataStorageService
{
    private static readonly string DataPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DataLimiter", "data.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AppData Load()
    {
        try
        {
            if (!File.Exists(DataPath)) return new AppData();
            var json = File.ReadAllText(DataPath);
            return JsonSerializer.Deserialize<AppData>(json, JsonOptions) ?? new AppData();
        }
        catch { return new AppData(); }
    }

    public void Save(AppData data)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DataPath)!);
            File.WriteAllText(DataPath, JsonSerializer.Serialize(data, JsonOptions));
        }
        catch { }
    }
}
