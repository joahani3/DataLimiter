using System.ComponentModel;
using System.Net.NetworkInformation;
using System.Windows;
using DataLimiter.Models;
using DataLimiter.Services;
using Microsoft.Win32;

namespace DataLimiter.Windows;

public class ProfileViewModel : INotifyPropertyChanged
{
    private double _limitGB;
    private bool _isUnlimited;
    private long _pastUsageMB;

    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string AdapterName { get; set; } = "";
    public string Ssid { get; set; } = "";
    public bool BlockWindowsUpdate { get; set; }
    public bool BlockOfficeUpdate { get; set; }
    public System.Windows.Visibility UpdateOptionVisibility =>
        Type == ConnectionType.WiFi ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    public string AdapterDisplay => string.IsNullOrEmpty(Ssid) ? AdapterName : $"{AdapterName} · {Ssid}";
    public ConnectionType Type { get; set; }
    public Dictionary<string, long> MonthlyUsageBytes { get; set; } = new();
    public Dictionary<string, long> PastUsageMBByMonth { get; set; } = new();
    public int Priority { get; set; } = 99;

    public double LimitGB
    {
        get => _limitGB;
        set { _limitGB = value; OnPropertyChanged(nameof(LimitGB)); }
    }

    public bool IsUnlimited
    {
        get => _isUnlimited;
        set { _isUnlimited = value; OnPropertyChanged(nameof(IsUnlimited)); OnPropertyChanged(nameof(LimitInputVisible)); }
    }

    public long PastUsageMB
    {
        get => _pastUsageMB;
        set { _pastUsageMB = value; OnPropertyChanged(nameof(PastUsageMB)); }
    }

    public System.Windows.Visibility LimitInputVisible =>
        IsUnlimited ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;

    public string TypeIcon => Type == ConnectionType.WiFi ? "📶" : "📱";
    public string TypeText => Type == ConnectionType.WiFi ? "WiFi" : "USB";
    public string TypeColor => Type == ConnectionType.WiFi ? "#1D4ED8" : "#065F46";

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public partial class SettingsWindow : Window
{
    private AppData _data;
    private readonly DataStorageService _storage;
    private List<ProfileViewModel> _profileVMs = new();

    public SettingsWindow(AppData data, DataStorageService storage)
    {
        InitializeComponent();
        _data = data;
        _storage = storage;
        LoadUI();
        MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try { DragMove(); } catch { }
    }

    private void LoadUI()
    {
        _profileVMs = _data.Profiles.OrderBy(p => p.Priority).Select(p => new ProfileViewModel
        {
            Id = p.Id,
            DisplayName = p.DisplayName,
            AdapterName = p.AdapterName,
            Ssid = p.Ssid,
            BlockWindowsUpdate = p.BlockWindowsUpdate,
            BlockOfficeUpdate = p.BlockOfficeUpdate,
            Type = p.Type,
            Priority = p.Priority,
            LimitGB = p.IsUnlimited ? 10 : p.MonthlyLimitMB / 1024.0,
            IsUnlimited = p.IsUnlimited,
            PastUsageMB = p.GetCurrentMonthPastUsageMB(),
            MonthlyUsageBytes = p.MonthlyUsageBytes,
            PastUsageMBByMonth = p.PastUsageMBByMonth
        }).ToList();
        ProfileList.ItemsSource = _profileVMs;

        RefreshAdapterManageList();

        StartupCheck.IsChecked = _data.Settings.StartWithWindows;
        PingIntervalBox.Text = _data.Settings.PingIntervalSeconds.ToString();
        Warn1Box.Text = _data.Settings.Warning1Percent.ToString();
        Warn2Box.Text = _data.Settings.Warning2Percent.ToString();
    }

    private bool _adapterTabIsWifi = true;

    private void AdapterTabWifi_Click(object sender, RoutedEventArgs e)
    {
        _adapterTabIsWifi = true;
        AdapterTabWifi.Background = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#6D28D9"));
        AdapterTabWifi.Foreground = System.Windows.Media.Brushes.White;
        AdapterTabUsb.Background = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2D2D4E"));
        AdapterTabUsb.Foreground = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#94A3B8"));
        RefreshAdapterManageList();
    }

    private void AdapterTabUsb_Click(object sender, RoutedEventArgs e)
    {
        _adapterTabIsWifi = false;
        AdapterTabUsb.Background = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#6D28D9"));
        AdapterTabUsb.Foreground = System.Windows.Media.Brushes.White;
        AdapterTabWifi.Background = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#2D2D4E"));
        AdapterTabWifi.Foreground = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#94A3B8"));
        RefreshAdapterManageList();
    }

    private void RefreshAdapterManageList()
    {
        var allInterfaces = NetworkInterface.GetAllNetworkInterfaces();
        IEnumerable<NetworkInterface> filtered = _adapterTabIsWifi
            ? allInterfaces.Where(i => i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                                    && !IsVirtualAdapter(i.Description))
            : allInterfaces.Where(i => (i.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                                     || i.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                                    && !IsVirtualAdapter(i.Description));

        var connectedNames = GetConnectedAdapterNames();

        var items = filtered.Select(i =>
        {
            var ssid = _adapterTabIsWifi && connectedNames.Contains(i.Name) ? WifiSsidService.GetSsid(i.Name) : "";
            _data.Settings.AdapterLastUsed.TryGetValue(i.Name, out var lastUsed);
            return new AdapterManageItem
            {
                Name = i.Name,
                Description = i.Description,
                IsHidden = _data.Settings.HiddenAdapters.Contains(i.Name),
                IsConnected = connectedNames.Contains(i.Name),
                LastUsedDate = lastUsed,
                CurrentSsid = ssid,
                RegisteredName = FindRegistered(i.Name, ssid, _adapterTabIsWifi)?.DisplayName
            };
        })
        .OrderBy(a => a.SortOrder)
        .ThenByDescending(a => a.LastUsedDate ?? "")
        .ThenBy(a => a.Name)
        .ToList();

        AdapterManageList.ItemsSource = items;
    }

    // 와이파이는 (어댑터, SSID) 조합으로 등록 여부 판단. SSID 미지정 프로필은 해당 어댑터 전체에 해당
    private ProfileViewModel? FindRegistered(string adapterName, string ssid, bool isWifi)
    {
        var sameAdapter = _profileVMs.Where(v => v.AdapterName == adapterName).ToList();
        if (!isWifi) return sameAdapter.FirstOrDefault();
        return sameAdapter.FirstOrDefault(v => !string.IsNullOrEmpty(v.Ssid) && v.Ssid == ssid);
    }

    private static HashSet<string> GetConnectedAdapterNames()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => (i.OperationalStatus == OperationalStatus.Up
                      || i.OperationalStatus == OperationalStatus.Unknown)
                     && i.NetworkInterfaceType != NetworkInterfaceType.Loopback
                     && i.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .Where(i => { try { return i.GetIPProperties().UnicastAddresses.Count > 0; } catch { return false; } })
            .Select(i => i.Name)
            .ToHashSet();
    }

    private void ToggleAdapterHidden_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string name)
        {
            if (_data.Settings.HiddenAdapters.Contains(name))
                _data.Settings.HiddenAdapters.Remove(name);
            else
                _data.Settings.HiddenAdapters.Add(name);

            RefreshAdapterManageList();
        }
    }

    private void CreateProfileFromAdapter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button btn || btn.Tag is not string adapterName) return;

        // 어댑터 타입 판단
        var iface = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(i => i.Name == adapterName);
        var connType = iface?.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
            ? ConnectionType.WiFi : ConnectionType.USB;

        var ssid = "";
        if (connType == ConnectionType.WiFi)
        {
            ssid = WifiSsidService.GetSsid(adapterName);
            if (string.IsNullOrEmpty(ssid))
            {
                MessageBox.Show("현재 접속 중인 WiFi(SSID)를 확인할 수 없습니다.\nWiFi에 연결한 후 다시 시도하세요.", "알림");
                return;
            }
        }

        // 이미 프로필이 있는지 확인
        var existing = FindRegistered(adapterName, ssid, connType == ConnectionType.WiFi);
        if (existing != null)
        {
            MessageBox.Show($"이미 '{existing.DisplayName}' 프로필이 있습니다.", "알림");
            return;
        }

        int nextPriority = _profileVMs.Count > 0 ? _profileVMs.Max(v => v.Priority) + 1 : 1;
        var vm = new ProfileViewModel
        {
            Id = Guid.NewGuid().ToString(),
            DisplayName = string.IsNullOrEmpty(ssid) ? adapterName : ssid,
            AdapterName = adapterName,
            Ssid = ssid,
            Type = connType,
            Priority = nextPriority,
            LimitGB = 10,
            IsUnlimited = false,
            PastUsageMB = 0
        };
        _profileVMs.Add(vm);
        ProfileList.ItemsSource = null;
        ProfileList.ItemsSource = _profileVMs;
        RefreshAdapterManageList();

        MessageBox.Show($"'{(string.IsNullOrEmpty(ssid) ? adapterName : ssid)}' 프로필이 추가됐습니다.\n저장 버튼을 눌러 적용하세요.", "프로필 추가");
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string id)
        {
            var target = _profileVMs.FirstOrDefault(v => v.Id == id);
            if (target == null) return;
            var result = MessageBox.Show(
                $"'{target.DisplayName}' 프로필을 삭제하시겠습니까?",
                "프로필 삭제", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                _profileVMs.Remove(target);
                ProfileList.ItemsSource = null;
                ProfileList.ItemsSource = _profileVMs;
                RefreshAdapterManageList();
            }
        }
    }

    private void DeleteAllProfiles_Click(object sender, RoutedEventArgs e)
    {
        if (_profileVMs.Count == 0) return;
        var result = MessageBox.Show(
            "등록된 모든 프로필을 삭제하시겠습니까?",
            "전체 삭제", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result == MessageBoxResult.Yes)
        {
            _profileVMs.Clear();
            ProfileList.ItemsSource = null;
            ProfileList.ItemsSource = _profileVMs;
            RefreshAdapterManageList();
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        // Apply settings
        _data.Settings.StartWithWindows = StartupCheck.IsChecked == true;
        if (int.TryParse(PingIntervalBox.Text, out var ping)) _data.Settings.PingIntervalSeconds = ping;
        if (int.TryParse(Warn1Box.Text, out var w1)) _data.Settings.Warning1Percent = w1;
        if (int.TryParse(Warn2Box.Text, out var w2)) _data.Settings.Warning2Percent = w2;

        // Rebuild profile list
        var existingMap = _data.Profiles.ToDictionary(p => p.Id);
        _data.Profiles = _profileVMs.Select(vm =>
        {
            var profile = existingMap.TryGetValue(vm.Id, out var existing)
                ? existing
                : new ConnectionProfile { Id = vm.Id };
            profile.DisplayName = vm.DisplayName;
            profile.AdapterName = vm.AdapterName;
            profile.Ssid = vm.Ssid;
            profile.BlockWindowsUpdate = vm.BlockWindowsUpdate;
            profile.BlockOfficeUpdate = vm.BlockOfficeUpdate;
            profile.Type = vm.Type;
            profile.Priority = vm.Priority;
            profile.MonthlyLimitMB = vm.IsUnlimited ? 0 : (long)(vm.LimitGB * 1024);
            profile.SetCurrentMonthPastUsageMB(vm.PastUsageMB);
            if (vm.MonthlyUsageBytes.Count > 0 && profile.MonthlyUsageBytes.Count == 0)
                profile.MonthlyUsageBytes = vm.MonthlyUsageBytes;
            if (vm.PastUsageMBByMonth.Count > 0)
                profile.PastUsageMBByMonth = vm.PastUsageMBByMonth;
            return profile;
        }).ToList();

        SetStartup(_data.Settings.StartWithWindows);
        _storage.Save(_data);
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private static void SetStartup(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true)!;
            if (enable)
                key.SetValue("DataLimiter", System.Reflection.Assembly.GetExecutingAssembly().Location);
            else
                key.DeleteValue("DataLimiter", false);
        }
        catch { }
    }

    private static bool IsVirtualAdapter(string description)
    {
        var d = description.ToLowerInvariant();
        return d.Contains("virtual") || d.Contains("hyper-v") || d.Contains("vmware") ||
               d.Contains("loopback") || d.Contains("bluetooth") || d.Contains("vpn") ||
               d.Contains("miniport") || d.Contains("tunneling") || d.Contains("isatap") ||
               d.Contains("teredo") || d.Contains("6to4") || d.Contains("hosted network") ||
               d.Contains("wi-fi direct") || d.Contains("wfp") || d.Contains("direct virtual") ||
               d.Contains("qos") || d.Contains("native wifi filter") || d.Contains("filter driver");
    }
}

public class AdapterManageItem
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsHidden { get; set; }
    public bool IsConnected { get; set; }
    public string? LastUsedDate { get; set; }
    public string? RegisteredName { get; set; }
    public string CurrentSsid { get; set; } = "";
    public string NameWithSsid => string.IsNullOrEmpty(CurrentSsid) ? Name : $"{Name} · {CurrentSsid}";

    public bool IsRegistered => RegisteredName != null;
    public string RegisteredText => $"[{RegisteredName}] 등록됨";
    public System.Windows.Visibility CreateBtnVisibility => IsRegistered ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    public System.Windows.Visibility RegisteredVisibility => IsRegistered ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public string StatusLabel
    {
        get
        {
            if (IsConnected) return "현재 연결 중";
            if (!string.IsNullOrEmpty(LastUsedDate))
            {
                // "yyyy-MM-dd" → "yyyy.MM.dd"
                return $"최근 {LastUsedDate!.Replace("-", ".")} 사용";
            }
            return "";
        }
    }

    public string StatusColor => IsConnected ? "#4ADE80" : "#64748B";
    public string ButtonLabel => IsHidden ? "표시" : "숨기기";
    public string ButtonColor => IsHidden ? "#1E3A5F" : "#7F1D1D";
    public string ButtonFg => IsHidden ? "#60A5FA" : "#FCA5A5";
    public int SortOrder => IsConnected ? 0 : !string.IsNullOrEmpty(LastUsedDate) ? 1 : 2;
}

