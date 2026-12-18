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
            AppData data;
            if (!File.Exists(DataPath))
                data = new AppData();
            else
            {
                var json = File.ReadAllText(DataPath);
                data = JsonSerializer.Deserialize<AppData>(json, JsonOptions) ?? new AppData();
            }
            NormalizePriorities(data);
            return data;
        }
        catch { return new AppData(); }
    }

    // 중복/동일 Priority가 있으면 현재 순서 기반으로 재할당
    private static void NormalizePriorities(AppData data)
    {
        var groups = data.Profiles.GroupBy(p => p.Priority).Where(g => g.Count() > 1).Any();
        bool hasAllSame = data.Profiles.Count > 0 &&
                          data.Profiles.Select(p => p.Priority).Distinct().Count() < data.Profiles.Count;
        if (hasAllSame)
        {
            for (int i = 0; i < data.Profiles.Count; i++)
                data.Profiles[i].Priority = i + 1;
        }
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
