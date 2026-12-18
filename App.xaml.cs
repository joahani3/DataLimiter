using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DataLimiter.Models;
using DataLimiter.Services;
using DataLimiter.Windows;
using Hardcodet.Wpf.TaskbarNotification;

namespace DataLimiter;

public partial class App : Application
{
    private TaskbarIcon? _trayIcon;
    private MainWindow? _dashboard;
    private DataStorageService _storage = null!;
    private NetworkMonitorService _monitor = null!;
    private ConnectionWatcherService _watcher = null!;
    private AppData _data = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _storage = new DataStorageService();
        _data = _storage.Load();

        _monitor = new NetworkMonitorService(_storage, _data);
        _watcher = new ConnectionWatcherService(_data);

        _monitor.ThresholdReached += OnThresholdReached;
        _monitor.LimitExceeded += OnLimitExceeded;
        _watcher.UsbDeviceConnected += OnUsbDeviceConnected;
        _watcher.WifiInternetStatusChanged += OnWifiInternetStatusChanged;

        _monitor.Start();
        _watcher.Start();

        InitTrayIcon();

        // Open dashboard on first run
        if (_data.Profiles.Count == 0)
            ShowDashboard();
    }

    private void InitTrayIcon()
    {
        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "DataLimiter",
            Icon = CreateTrayIcon(),
        };
        _trayIcon.TrayMouseDoubleClick += (s, e) => ShowDashboard();
        _trayIcon.ContextMenu = BuildTrayMenu();
    }

    private static System.Drawing.Icon CreateTrayIcon()
    {
        // Create a simple 16x16 icon programmatically
        using var bmp = new System.Drawing.Bitmap(16, 16);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.Transparent);
        g.FillEllipse(System.Drawing.Brushes.MediumPurple, 1, 1, 14, 14);
        g.DrawString("D", new System.Drawing.Font("Arial", 8, System.Drawing.FontStyle.Bold),
            System.Drawing.Brushes.White, 2f, 2f);
        var hIcon = bmp.GetHicon();
        return System.Drawing.Icon.FromHandle(hIcon);
    }

    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E")) };

        var dashboard = new MenuItem { Header = "📊 대시보드 열기", Foreground = Brushes.White };
        dashboard.Click += (s, e) => ShowDashboard();

        var separator = new Separator { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D4E")) };

        var statusHeader = new MenuItem { Header = "연결 상태", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B")), IsEnabled = false };

        var separator2 = new Separator { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D4E")) };

        var exit = new MenuItem { Header = "❌ 종료", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444")) };
        exit.Click += (s, e) => ExitApp();

        menu.Items.Add(dashboard);
        menu.Items.Add(separator);
        menu.Items.Add(statusHeader);
        menu.Items.Add(separator2);
        menu.Items.Add(exit);

        return menu;
    }

    private void ShowDashboard()
    {
        if (_dashboard == null || !_dashboard.IsLoaded)
        {
            _dashboard = new MainWindow(_data, _storage, _monitor);
        }
        _dashboard.Show();
        _dashboard.Activate();
        _dashboard.WindowState = WindowState.Normal;
    }

    private void OnThresholdReached(ConnectionProfile profile, int percent)
    {
        Dispatcher.Invoke(() =>
        {
            _trayIcon?.ShowBalloonTip(
                "DataLimiter 경고",
                $"⚠️ {profile.DisplayName}: 월 한도의 {percent}% 사용",
                BalloonIcon.Warning);
        });
    }

    private void OnLimitExceeded(ConnectionProfile profile)
    {
        Dispatcher.Invoke(() =>
        {
            profile.IsBlocked = true;
            ConnectionWatcherService.SetAdapterEnabled(profile.AdapterName, false);
            _storage.Save(_data);
            _dashboard?.RefreshUI();

            _trayIcon?.ShowBalloonTip(
                "DataLimiter - 한도 초과",
                $"🚫 {profile.DisplayName}: 월 한도 초과로 연결을 차단했습니다",
                BalloonIcon.Error);
        });
    }

    private void OnUsbDeviceConnected(string adapterName, string adapterDescription)
    {
        // 이미 등록된 프로필인지 확인
        if (_data.Profiles.Any(p => p.AdapterName == adapterName)) return;

        Dispatcher.Invoke(() =>
        {
            var popup = new UsbDetectedWindow(adapterName, adapterDescription);
            popup.ShowDialog();

            if (popup.Registered)
            {
                var profile = new ConnectionProfile
                {
                    DisplayName = popup.ChosenDisplayName,
                    AdapterName = adapterName,
                    Type = ConnectionType.USB,
                    MonthlyLimitMB = 10240
                };
                _data.Profiles.Add(profile);
                _storage.Save(_data);
                _monitor.UpdateData(_data);
                _watcher.UpdateData(_data);
                _dashboard?.UpdateData(_data);
            }
        });
    }

    private void OnWifiInternetStatusChanged(bool isOk)
    {
        Dispatcher.Invoke(() =>
        {
            _dashboard?.SetInternetStatus(isOk);

            if (!isOk)
            {
                // WiFi 인터넷 끊김 → USB로 전환 (메트릭 조정)
                var wifiProfiles = _data.Profiles.Where(p => p.Type == ConnectionType.WiFi && !p.IsBlocked);
                var usbProfiles = _data.Profiles.Where(p => p.Type == ConnectionType.USB && !p.IsBlocked);

                foreach (var w in wifiProfiles)
                    ConnectionWatcherService.SetAdapterMetric(w.AdapterName, 9999);
                foreach (var u in usbProfiles)
                    ConnectionWatcherService.SetAdapterMetric(u.AdapterName, 10);

                var usbName = usbProfiles.FirstOrDefault()?.DisplayName ?? "USB";
                _dashboard?.SetActiveAdapter(usbName + " (USB 대체)");

                _trayIcon?.ShowBalloonTip(
                    "DataLimiter",
                    $"WiFi 인터넷 끊김 → {usbName}(USB)로 전환",
                    BalloonIcon.Info);
            }
            else
            {
                // WiFi 복구 → 우선순위 복원
                var wifiProfiles = _data.Profiles.Where(p => p.Type == ConnectionType.WiFi && !p.IsBlocked);
                var usbProfiles = _data.Profiles.Where(p => p.Type == ConnectionType.USB && !p.IsBlocked);

                foreach (var w in wifiProfiles)
                    ConnectionWatcherService.SetAdapterMetric(w.AdapterName, 10);
                foreach (var u in usbProfiles)
                    ConnectionWatcherService.SetAdapterMetric(u.AdapterName, 9999);

                var wifiName = wifiProfiles.FirstOrDefault()?.DisplayName ?? "WiFi";
                _dashboard?.SetActiveAdapter(wifiName);
            }
        });
    }

    public void RequestExit() => ExitApp();

    private void ExitApp()
    {
        _monitor.Stop();
        _watcher.Stop();
        _storage.Save(_data);
        _trayIcon?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _monitor?.Dispose();
        _watcher?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}
