using System.Diagnostics;
using System.Management;
using System.Net.NetworkInformation;
using System.Timers;
using DataLimiter.Models;

namespace DataLimiter.Services;

public class ConnectionWatcherService : IDisposable
{
    private AppData _data;
    private readonly System.Timers.Timer _pingTimer;
    private readonly System.Timers.Timer _adapterPollTimer;
    private ManagementEventWatcher? _usbWatcher;
    private bool _wifiInternetOk = true;
    private HashSet<string> _knownAdapters = new();

    public event Action<string, string>? UsbDeviceConnected;   // adapterName, description
    public event Action<string>? UsbDeviceDisconnected;
    public event Action<bool>? WifiInternetStatusChanged;

    public ConnectionWatcherService(AppData data)
    {
        _data = data;
        _pingTimer = new System.Timers.Timer(data.Settings.PingIntervalSeconds * 1000);
        _pingTimer.Elapsed += async (s, e) => await CheckWifiInternetAsync();

        _adapterPollTimer = new System.Timers.Timer(2000);
        _adapterPollTimer.Elapsed += OnAdapterPoll;
    }

    public void Start()
    {
        InitKnownAdapters();
        StartWmiWatcher();
        _adapterPollTimer.Start();
        _pingTimer.Start();
        Task.Run(CheckWifiInternetAsync);
    }

    public void Stop()
    {
        _pingTimer.Stop();
        _adapterPollTimer.Stop();
        _usbWatcher?.Stop();
    }

    public void UpdateData(AppData data) => _data = data;

    private void InitKnownAdapters()
    {
        foreach (var iface in NetworkInterface.GetAllNetworkInterfaces())
            _knownAdapters.Add(iface.Name);
    }

    private void OnAdapterPoll(object? sender, ElapsedEventArgs e)
    {
        var current = NetworkInterface.GetAllNetworkInterfaces()
            .ToDictionary(i => i.Name, i => i);

        foreach (var iface in current.Values)
        {
            if (!_knownAdapters.Contains(iface.Name))
            {
                _knownAdapters.Add(iface.Name);
                if (IsUsbTethering(iface))
                    UsbDeviceConnected?.Invoke(iface.Name, iface.Description);
            }
        }

        var removed = _knownAdapters.Where(n => !current.ContainsKey(n)).ToList();
        foreach (var name in removed)
        {
            _knownAdapters.Remove(name);
            UsbDeviceDisconnected?.Invoke(name);
        }
    }

    private static bool IsVirtualAdapter(string desc)
    {
        var d = desc.ToLowerInvariant();
        return d.Contains("native wifi") || d.Contains("qos packet") ||
               d.Contains("wfp") || d.Contains("wi-fi direct") ||
               d.Contains("hosted network") || d.Contains("filter driver") ||
               d.Contains("virtual") || d.Contains("loopback") ||
               d.Contains("miniport") || d.Contains("multiplexor");
    }

    private static bool IsUsbTethering(NetworkInterface iface)
    {
        if (IsVirtualAdapter(iface.Description)) return false;
        var desc = iface.Description.ToLowerInvariant();
        return desc.Contains("rndis") || desc.Contains("android") ||
               desc.Contains("gadget") || desc.Contains("iphone") ||
               desc.Contains("samsung") || desc.Contains("usb ethernet") ||
               (iface.NetworkInterfaceType == NetworkInterfaceType.Ethernet &&
                (desc.Contains("mobile") || desc.Contains("phone") || desc.Contains("lte")));
    }

    private void StartWmiWatcher()
    {
        try
        {
            var query = new WqlEventQuery(
                "SELECT * FROM __InstanceCreationEvent WITHIN 2 WHERE TargetInstance ISA 'Win32_NetworkAdapter'");
            _usbWatcher = new ManagementEventWatcher(query);
            _usbWatcher.EventArrived += (s, e) =>
            {
                try
                {
                    var adapter = (ManagementBaseObject)e.NewEvent["TargetInstance"];
                    var name = adapter["NetConnectionID"]?.ToString() ?? "";
                    var desc = adapter["Description"]?.ToString() ?? "";
                    if (!string.IsNullOrEmpty(name) && IsUsbTetheringByDesc(desc))
                        UsbDeviceConnected?.Invoke(name, desc);
                }
                catch { }
            };
            _usbWatcher.Start();
        }
        catch { }
    }

    private static bool IsUsbTetheringByDesc(string desc)
    {
        if (IsVirtualAdapter(desc)) return false;
        var d = desc.ToLowerInvariant();
        return d.Contains("rndis") || d.Contains("android") || d.Contains("gadget") ||
               d.Contains("iphone") || d.Contains("samsung") || d.Contains("usb ethernet");
    }

    private async Task CheckWifiInternetAsync()
    {
        bool ok = await PingAsync(_data.Settings.PingTarget);
        if (ok != _wifiInternetOk)
        {
            _wifiInternetOk = ok;
            WifiInternetStatusChanged?.Invoke(ok);
        }
    }

    private static async Task<bool> PingAsync(string host)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 3000);
            return reply.Status == IPStatus.Success;
        }
        catch { return false; }
    }

    public static void SetAdapterMetric(string adapterName, int metric)
    {
        RunNetsh($"interface ip set interface \"{adapterName}\" metric={metric}");
    }

    // 프로필 단위 차단: SSID 지정 WiFi는 해당 SSID만 차단(어댑터는 유지), 그 외는 어댑터 비활성화
    public static void BlockProfile(ConnectionProfile p)
    {
        if (IsSsidProfile(p))
        {
            RunNetsh($"wlan add filter permission=block ssid=\"{p.Ssid}\" networktype=infrastructure");
            if (WifiSsidService.GetSsid(p.AdapterName) == p.Ssid)
                RunNetsh($"wlan disconnect interface=\"{p.AdapterName}\"");
        }
        else SetAdapterEnabled(p.AdapterName, false);
    }

    public static void UnblockProfile(ConnectionProfile p)
    {
        if (IsSsidProfile(p))
            RunNetsh($"wlan delete filter permission=block ssid=\"{p.Ssid}\" networktype=infrastructure");
        else SetAdapterEnabled(p.AdapterName, true);
    }

    private static bool IsSsidProfile(ConnectionProfile p)
        => p.Type == ConnectionType.WiFi && !string.IsNullOrEmpty(p.Ssid);

    public static void SetAdapterEnabled(string adapterName, bool enabled)
    {
        RunNetsh($"interface set interface \"{adapterName}\" admin={(enabled ? "enable" : "disable")}");
    }

    // 저장된 WLAN 프로필(이름 = SSID)로 해당 SSID에 접속 요청
    public static (bool ok, string message) ConnectWifi(string adapterName, string ssid)
    {
        try
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            System.Text.Encoding enc;
            try { enc = System.Text.Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { enc = System.Text.Encoding.UTF8; }

            using var p = new Process();
            p.StartInfo = new ProcessStartInfo("netsh",
                $"wlan connect name=\"{ssid}\" ssid=\"{ssid}\" interface=\"{adapterName}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = enc,
                StandardErrorEncoding = enc
            };
            p.Start();
            var output = (p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd()).Trim();
            p.WaitForExit(10000);
            return (p.ExitCode == 0, output);
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static void RunNetsh(string args)
    {
        try
        {
            using var p = new Process();
            p.StartInfo = new ProcessStartInfo("netsh", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            p.Start();
            p.WaitForExit(5000);
        }
        catch { }
    }

    public void Dispose()
    {
        _pingTimer.Dispose();
        _adapterPollTimer.Dispose();
        _usbWatcher?.Dispose();
    }
}
