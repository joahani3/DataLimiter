namespace DataLimiter.Models;

public class AppData
{
    public List<ConnectionProfile> Profiles { get; set; } = new();
    public AppSettings Settings { get; set; } = new();
}

public class AppSettings
{
    public bool StartWithWindows { get; set; } = true;
    public int PingIntervalSeconds { get; set; } = 30;
    public string PingTarget { get; set; } = "8.8.8.8";
    public int Warning1Percent { get; set; } = 80;
    public int Warning2Percent { get; set; } = 90;
    // 어댑터 추가 목록에서 숨길 어댑터 이름 목록
    public List<string> HiddenAdapters { get; set; } = new();
    // 어댑터별 마지막 사용일 (어댑터명 → "yyyy-MM-dd")
    public Dictionary<string, string> AdapterLastUsed { get; set; } = new();
}
