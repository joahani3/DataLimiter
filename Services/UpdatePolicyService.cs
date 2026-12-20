using DataLimiter.Models;
using Microsoft.Win32;

namespace DataLimiter.Services;

/// <summary>
/// 접속 중인 SSID의 프로필에 "업데이트 차단"이 켜져 있으면 Windows Update / Office 자동 업데이트 정책을 적용하고,
/// 해당 SSID에서 벗어나면 원복한다. 이 앱이 건 정책에는 마커 값을 남겨 사용자 기존 정책은 건드리지 않는다.
/// </summary>
public static class UpdatePolicyService
{
    private const string Marker = "DataLimiterManaged";
    private const string WuKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
    private const string OfficeKey = @"SOFTWARE\Policies\Microsoft\office\16.0\common\officeupdate";

    private static bool? _wuApplied;
    private static bool? _officeApplied;

    public static void Evaluate(AppData data)
    {
        bool wu = false, office = false;
        var ssids = WifiSsidService.GetAll();
        foreach (var p in data.Profiles)
        {
            if (!p.IsEnabled || p.Type != ConnectionType.WiFi || string.IsNullOrEmpty(p.Ssid)) continue;
            if (!ssids.TryGetValue(p.AdapterName, out var cur) || cur != p.Ssid) continue;
            wu |= p.BlockWindowsUpdate;
            office |= p.BlockOfficeUpdate;
        }

        if (_wuApplied != wu)
        {
            Toggle(WuKey, "NoAutoUpdate", 1, wu);
            _wuApplied = wu;
        }
        if (_officeApplied != office)
        {
            Toggle(OfficeKey, "EnableAutomaticUpdates", 0, office);
            _officeApplied = office;
        }
    }

    public static void ClearAll()
    {
        Toggle(WuKey, "NoAutoUpdate", 1, false);
        Toggle(OfficeKey, "EnableAutomaticUpdates", 0, false);
        _wuApplied = _officeApplied = false;
    }

    private static void Toggle(string subKey, string valueName, int blockValue, bool block)
    {
        try
        {
            if (block)
            {
                using var key = Registry.LocalMachine.CreateSubKey(subKey);
                // 사용자가 직접 설정한 정책이 있으면(마커 없음) 덮어쓰지 않는다
                if (key.GetValue(valueName) != null && key.GetValue(Marker) == null) return;
                key.SetValue(valueName, blockValue, RegistryValueKind.DWord);
                key.SetValue(Marker, 1, RegistryValueKind.DWord);
            }
            else
            {
                using var key = Registry.LocalMachine.OpenSubKey(subKey, writable: true);
                if (key == null || key.GetValue(Marker) == null) return;
                key.DeleteValue(valueName, false);
                key.DeleteValue(Marker, false);
            }
        }
        catch { }
    }
}
