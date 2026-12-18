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
    private readonly Dictionary<string, long> _currentSpeed = new(); // bytes/sec
    private DateTime _lastSave = DateTime.Now;

    public event Action<ConnectionProfile, int>? ThresholdReached;
    public event Action<ConnectionProfile>? LimitExceeded;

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
                        // 마지막 사용일 기록
                        _data.Settings.AdapterLastUsed[iface.Name] = DateTime.Now.ToString("yyyy-MM-dd");

                        var profile = _data.Profiles.FirstOrDefault(
                            p => p.AdapterName == iface.Name && p.IsEnabled && !p.IsBlocked);
                        if (profile != null)
                        {
                            var prevPct = (int)profile.GetUsagePercent();
                            profile.AddUsageBytes(delta);
                            var newPct = (int)profile.GetUsagePercent();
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

    private void CheckThresholds(ConnectionProfile profile, int prev, int current)
    {
        int[] thresholds = { _data.Settings.Warning1Percent, _data.Settings.Warning2Percent, 100 };
        foreach (var t in thresholds)
        {
            if (prev < t && current >= t)
            {
                if (t >= 100)
                    LimitExceeded?.Invoke(profile);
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
