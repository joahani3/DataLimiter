using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace DataLimiter.Services;

/// <summary>어댑터 이름 → 현재 접속 중인 SSID (netsh wlan show interfaces). 3초간 캐시.</summary>
public static class WifiSsidService
{
    private static readonly object _lock = new();
    private static Dictionary<string, string> _cache = new();
    private static DateTime _cachedAt = DateTime.MinValue;

    public static string GetSsid(string adapterName)
    {
        var map = GetAll();
        return map.TryGetValue(adapterName, out var s) ? s : "";
    }

    public static Dictionary<string, string> GetAll()
    {
        lock (_lock)
        {
            if ((DateTime.Now - _cachedAt).TotalSeconds < 3) return _cache;
            _cache = Query();
            _cachedAt = DateTime.Now;
            return _cache;
        }
    }

    /// <summary>cmd로 chcp 65001을 먼저 적용해 로캘과 무관하게 UTF-8로 netsh 출력을 읽는다.</summary>
    public static (int exitCode, string output) RunNetshUtf8(string netshArgs)
    {
        using var p = new Process();
        p.StartInfo = new ProcessStartInfo("cmd.exe", $"/c chcp 65001 >nul & netsh {netshArgs} 2>&1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        p.Start();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(10000);
        return (p.ExitCode, output.Trim());
    }

    private static Dictionary<string, string> Query()
    {
        var result = new Dictionary<string, string>();
        try
        {
            var (_, output) = RunNetshUtf8("wlan show interfaces");

            // 인터페이스 블록은 빈 줄로 구분. 블록의 첫 "키 : 값" 줄이 어댑터 이름(로케일 무관).
            string? name = null;
            foreach (var raw in output.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) { name = null; continue; }
                var idx = line.IndexOf(':');
                if (idx < 0) continue;
                var key = line[..idx].Trim();
                var val = line[(idx + 1)..].Trim();
                if (val.Length == 0) continue;
                if (name == null) { name = val; continue; }
                if (key == "SSID") result[name] = val;
            }
        }
        catch { }
        return result;
    }
}
