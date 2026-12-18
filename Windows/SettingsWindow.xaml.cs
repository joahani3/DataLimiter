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

    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string AdapterName { get; set; } = "";
    public ConnectionType Type { get; set; }
    public Dictionary<string, long> MonthlyUsageBytes { get; set; } = new();

    public double LimitGB
    {
        get => _limitGB;
        set { _limitGB = value; OnPropertyChanged(nameof(LimitGB)); }
    }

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
        _profileVMs = _data.Profiles.Select(p => new ProfileViewModel
        {
            Id = p.Id,
            DisplayName = p.DisplayName,
            AdapterName = p.AdapterName,
            Type = p.Type,
            LimitGB = p.MonthlyLimitMB / 1024.0,
            MonthlyUsageBytes = p.MonthlyUsageBytes
        }).ToList();
        ProfileList.ItemsSource = _profileVMs;

        // 타입 콤보
        TypeCombo.ItemsSource = new[] { "WiFi", "USB 테더링" };
        TypeCombo.SelectedIndex = 0;

        RefreshAdapterList();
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
            ? allInterfaces.Where(i => i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            : allInterfaces.Where(i => (i.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                                     || i.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                                    && !IsVirtualAdapter(i.Description));

        var connectedNames = GetConnectedAdapterNames();

        var items = filtered.Select(i =>
        {
            _data.Settings.AdapterLastUsed.TryGetValue(i.Name, out var lastUsed);
            return new AdapterManageItem
            {
                Name = i.Name,
                Description = i.Description,
                IsHidden = _data.Settings.HiddenAdapters.Contains(i.Name),
                IsConnected = connectedNames.Contains(i.Name),
                LastUsedDate = lastUsed
            };
        })
        .OrderBy(a => a.SortOrder)
        .ThenByDescending(a => a.LastUsedDate ?? "")
        .ThenBy(a => a.Name)
        .ToList();

        AdapterManageList.ItemsSource = items;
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
            RefreshAdapterList(); // 추가 콤보박스도 갱신
        }
    }

    private void TypeCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        => RefreshAdapterList();

    private void RefreshAdapterList()
    {
        var allInterfaces = NetworkInterface.GetAllNetworkInterfaces();
        List<AdapterItem> adapters;

        var hidden = _data.Settings.HiddenAdapters;

        if (TypeCombo.SelectedIndex == 0) // WiFi
        {
            adapters = allInterfaces
                .Where(i => i.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                .Where(i => !hidden.Contains(i.Name))
                .Select(i => new AdapterItem(i.Name, i.Description, ConnectionType.WiFi))
                .OrderBy(a => a.Name).ToList();
        }
        else // USB 테더링
        {
            adapters = allInterfaces
                .Where(i => i.NetworkInterfaceType == NetworkInterfaceType.Ethernet
                         || i.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                .Where(i => !IsVirtualAdapter(i.Description))
                .Where(i => !hidden.Contains(i.Name))
                .Select(i => new AdapterItem(i.Name, i.Description, ConnectionType.USB))
                .OrderBy(a => a.Name).ToList();
        }

        WifiAdapterCombo.DisplayMemberPath = "Display";
        WifiAdapterCombo.SelectedValuePath = "Name";
        WifiAdapterCombo.ItemsSource = adapters;
        if (adapters.Count > 0) WifiAdapterCombo.SelectedIndex = 0;
    }

    private void AddWifi_Click(object sender, RoutedEventArgs e)
    {
        var name = NewWifiName.Text.Trim();
        var selectedAdapter = WifiAdapterCombo.SelectedItem as AdapterItem;
        var adapter = selectedAdapter?.Name ?? "";
        if (string.IsNullOrEmpty(adapter)) { MessageBox.Show("어댑터를 선택하세요."); return; }

        if (!double.TryParse(NewWifiLimit.Text, out var limitGB) || limitGB <= 0)
        { MessageBox.Show("올바른 한도(GB)를 입력하세요."); return; }

        var connType = TypeCombo.SelectedIndex == 0 ? ConnectionType.WiFi : ConnectionType.USB;
        var vm = new ProfileViewModel
        {
            Id = Guid.NewGuid().ToString(),
            DisplayName = string.IsNullOrEmpty(name) ? adapter : name,
            AdapterName = adapter,
            Type = connType,
            LimitGB = limitGB
        };
        _profileVMs.Add(vm);
        ProfileList.ItemsSource = null;
        ProfileList.ItemsSource = _profileVMs;
        NewWifiName.Clear();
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
            profile.Type = vm.Type;
            profile.MonthlyLimitMB = (long)(vm.LimitGB * 1024);
            if (vm.MonthlyUsageBytes.Count > 0 && profile.MonthlyUsageBytes.Count == 0)
                profile.MonthlyUsageBytes = vm.MonthlyUsageBytes;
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
               d.Contains("teredo") || d.Contains("6to4");
    }
}

public class AdapterManageItem
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsHidden { get; set; }
    public bool IsConnected { get; set; }
    public string? LastUsedDate { get; set; }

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

public class AdapterItem
{
    public string Name { get; }
    public string Description { get; }
    public ConnectionType Type { get; }
    public string Display => $"{Name}  ({Description})";

    public AdapterItem(string name, string description, ConnectionType type)
    {
        Name = name;
        Description = description;
        Type = type;
    }
}
