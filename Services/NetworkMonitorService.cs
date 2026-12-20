using System.Net.NetworkInformation;
using System.Timers;
using DataLimiter.Models;

namespace DataLimiter.Services;

public class NetworkMonitorService : IDisposable
{
    private readonly DataStorageService _storage;
    private AppData _data;
    private readonly System.Timers.Timer _timer;
    private readonly Dictionary<string, long> _lastBytes = new();
    private readonly Dictionary<string, long> _currentSpeed = new();
    private DateTime _lastSave = DateTime.Now;
    private string _currentMonth = DateTime.Now.ToString("yyyy-MM");

    public event Action<ConnectionProfile, int>? ThresholdReached;
    public event Action<ConnectionProfile>? LimitExceeded;
    public event Action? MonthChanged;

    public NetworkMonitorService(DataStorageService storage, AppData data)
    {
        _storage = storage;
        _data = data;
        _timer = new System.Timers.Timer(1000);
        _timer.Elapsed += OnTimerElapsed;
    }

    public void Start()
    {
        InitializeLastBytes();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    public void UpdateData(AppData data) => _data = data;

    public long GetCurrentSpeedBytes(string adapterName)
        => _currentSpeed.TryGetValue(adapterName, out var s) ? s : 0;

    private void InitializeLastBytes()
    {
        foreach (var iface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (iface.OperationalStatus == OperationalStatus.Up)
            {
                try
                {
                    var stats = iface.GetIPv4Statistics();
                    _lastBytes[iface.Name] = stats.BytesReceived + stats.BytesSent;
                }
                catch { }
            }
        }
    }

    private void OnTimerElapsed(object? sender, ElapsedEventArgs e)
    {
        // 월 변경 감지
        var nowMonth = DateTime.Now.ToString("yyyy-MM");
        if (nowMonth != _currentMonth)
        {
            _currentMonth = nowMonth;
            OnMonthChanged();
        }

        foreach (var iface in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (iface.OperationalStatus != OperationalStatus.Up) continue;
            try
            {
                var stats = iface.GetIPv4Statistics();
                var current = stats.BytesReceived + stats.BytesSent;

                if (_lastBytes.TryGetValue(iface.Name, out var last))
                {
                    var delta = Math.Max(0, current - last);
                    _currentSpeed[iface.Name] = delta;

                    if (delta > 0)
                    {
                        _data.Settings.AdapterLastUsed[iface.Name] = DateTime.Now.ToString("yyyy-MM-dd");

                        var ssid = iface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                            ? WifiSsidService.GetSsid(iface.Name) : "";
                        // SSID가 정확히 일치하는 프로필 우선, 없으면 SSID 미지정 프로필
                        var candidates = _data.Profiles
                            .Where(p => p.IsEnabled && !p.IsBlocked && p.Matches(iface.Name, ssid))
                            .ToList();
                        var profile = candidates.FirstOrDefault(p => !string.IsNullOrEmpty(p.Ssid))
                                      ?? candidates.FirstOrDefault();
                        if (profile != null)
                        {
                            var prevPct = (int)profile.GetUsagePercent();
                            profile.AddUsageBytes(delta);
                            var newPct = (int)profile.GetUsagePercent();
                            if (!profile.IsUnlimited)
                                CheckThresholds(profile, prevPct, newPct);
                        }
                    }
                }
                _lastBytes[iface.Name] = current;
            }
            catch { }
        }

        if ((DateTime.Now - _lastSave).TotalSeconds >= 30)
        {
            _storage.Save(_data);
            _lastSave = DateTime.Now;
        }
    }

    private void OnMonthChanged()
    {
        // 새 달 시작 시 차단 해제
        foreach (var profile in _data.Profiles)
        {
            if (profile.IsBlocked) ConnectionWatcherService.UnblockProfile(profile);
            profile.IsBlocked = false;
        }

        _storage.Save(_data);
        MonthChanged?.Invoke();
    }

    private void CheckThresholds(ConnectionProfile profile, int prev, int current)
    {
        var w1 = profile.CustomWarning1Percent ?? _data.Settings.Warning1Percent;
        var w2 = profile.CustomWarning2Percent ?? _data.Settings.Warning2Percent;
        int[] thresholds = { w1, w2, 100 };
        foreach (var t in thresholds)
        {
            if (prev < t && current >= t)
            {
                if (t >= 100)
                {
                    if (profile.AutoBlockOnLimit)
                        LimitExceeded?.Invoke(profile);
                }
                else
                    ThresholdReached?.Invoke(profile, t);
            }
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
    }
}
