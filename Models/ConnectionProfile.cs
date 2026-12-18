namespace DataLimiter.Models;

public enum ConnectionType { WiFi, USB }

public class ConnectionProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string DisplayName { get; set; } = "";
    public ConnectionType Type { get; set; }
    public string AdapterName { get; set; } = "";
    public long MonthlyLimitMB { get; set; } = 10240;
    public bool IsEnabled { get; set; } = true;
    public bool IsBlocked { get; set; } = false;

    // Key: "yyyy-MM", Value: bytes
    public Dictionary<string, long> MonthlyUsageBytes { get; set; } = new();

    public long GetCurrentMonthUsageBytes()
    {
        var key = DateTime.Now.ToString("yyyy-MM");
        return MonthlyUsageBytes.TryGetValue(key, out var val) ? val : 0;
    }

    public void AddUsageBytes(long bytes)
    {
        var key = DateTime.Now.ToString("yyyy-MM");
        MonthlyUsageBytes.TryAdd(key, 0);
        MonthlyUsageBytes[key] += bytes;
    }

    public double GetUsagePercent()
    {
        if (MonthlyLimitMB <= 0) return 0;
        return (double)GetCurrentMonthUsageBytes() / (MonthlyLimitMB * 1024L * 1024L) * 100.0;
    }

    public string GetUsageText()
    {
        double usedMB = GetCurrentMonthUsageBytes() / 1024.0 / 1024.0;
        double limitMB = MonthlyLimitMB;
        return usedMB >= 1024
            ? $"{usedMB / 1024:F2} GB / {limitMB / 1024:F1} GB"
            : $"{usedMB:F0} MB / {limitMB / 1024:F1} GB";
    }
}
