namespace DataLimiter.Models;

public enum ConnectionType { WiFi, USB }

public class ConnectionProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string DisplayName { get; set; } = "";
    public ConnectionType Type { get; set; }
    public string AdapterName { get; set; } = "";
    // WiFi 전용: 접속 SSID. 비어 있으면(이전 버전 데이터) 시작 시 현재 접속 SSID로 자동 지정됨
    public string Ssid { get; set; } = "";

    // 이 SSID에 접속 중일 때 업데이트 자동 다운로드 차단
    public bool BlockWindowsUpdate { get; set; }
    public bool BlockOfficeUpdate { get; set; }

    public bool Matches(string adapterName, string currentSsid)
        => AdapterName == adapterName
           && (Type != ConnectionType.WiFi || (!string.IsNullOrEmpty(Ssid) && Ssid == currentSsid));
    // 0 = unlimited
    public long MonthlyLimitMB { get; set; } = 10240;
    public bool IsEnabled { get; set; } = true;
    public bool IsBlocked { get; set; } = false;
    public int Priority { get; set; } = 99;              // 낮을수록 높은 우선순위
    public int? CustomWarning1Percent { get; set; }       // null = 전역 설정 사용
    public int? CustomWarning2Percent { get; set; }       // null = 전역 설정 사용
    public bool AutoBlockOnLimit { get; set; } = true;   // 100% 도달 시 자동 차단

    // Key: "yyyy-MM", Value: bytes tracked by this app
    public Dictionary<string, long> MonthlyUsageBytes { get; set; } = new();

    // Key: "yyyy-MM-dd", Value: bytes per day
    public Dictionary<string, long> DailyUsageBytes { get; set; } = new();

    // Key: "yyyy-MM", Value: MB entered manually (past usage before app installation)
    public Dictionary<string, long> PastUsageMBByMonth { get; set; } = new();

    public bool IsUnlimited => MonthlyLimitMB <= 0;

    public long GetCurrentMonthUsageBytes()
    {
        var key = DateTime.Now.ToString("yyyy-MM");
        var tracked = MonthlyUsageBytes.TryGetValue(key, out var val) ? val : 0;
        var past = PastUsageMBByMonth.TryGetValue(key, out var pastMB) ? pastMB * 1024L * 1024L : 0;
        return tracked + past;
    }

    public void AddUsageBytes(long bytes)
    {
        var monthKey = DateTime.Now.ToString("yyyy-MM");
        MonthlyUsageBytes.TryAdd(monthKey, 0);
        MonthlyUsageBytes[monthKey] += bytes;

        var dayKey = DateTime.Now.ToString("yyyy-MM-dd");
        DailyUsageBytes.TryAdd(dayKey, 0);
        DailyUsageBytes[dayKey] += bytes;
    }

    public double GetUsagePercent()
    {
        if (IsUnlimited) return 0;
        return (double)GetCurrentMonthUsageBytes() / (MonthlyLimitMB * 1024L * 1024L) * 100.0;
    }

    public string GetUsageText()
    {
        double usedGB = GetCurrentMonthUsageBytes() / 1024.0 / 1024.0 / 1024.0;
        double usedMB = GetCurrentMonthUsageBytes() / 1024.0 / 1024.0;

        if (IsUnlimited)
            return usedGB >= 1 ? $"{usedGB:F2} GB / 무제한" : $"{usedMB:F0} MB / 무제한";

        double limitGB = MonthlyLimitMB / 1024.0;
        return usedGB >= 1
            ? $"{usedGB:F2} GB / {limitGB:F1} GB"
            : $"{usedMB:F0} MB / {limitGB:F1} GB";
    }

    // 이번 달 과거 사용량(MB)
    public long GetCurrentMonthPastUsageMB()
    {
        var key = DateTime.Now.ToString("yyyy-MM");
        return PastUsageMBByMonth.TryGetValue(key, out var v) ? v : 0;
    }

    public void SetCurrentMonthPastUsageMB(long mb)
    {
        var key = DateTime.Now.ToString("yyyy-MM");
        PastUsageMBByMonth[key] = mb;
    }
}
