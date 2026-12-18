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
        _monitor.MonthChanged += OnMonthChanged;
        _watcher.UsbDeviceConnected += OnUsbDeviceConnected;
        _watcher.WifiInternetStatusChanged += OnWifiInternetStatusChanged;

        _monitor.Start();
        _watcher.Start();
        ApplyRouting(); // 앱 시작 시 초기 메트릭 설정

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

    private void OnMonthChanged()
    {
        Dispatcher.Invoke(() =>
        {
            _dashboard?.RefreshUI();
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
                int nextPriority = _data.Profiles.Count > 0
                    ? _data.Profiles.Max(p => p.Priority) + 1 : 1;
                var profile = new ConnectionProfile
                {
                    DisplayName = popup.ChosenDisplayName,
                    AdapterName = adapterName,
                    Type = ConnectionType.USB,
                    MonthlyLimitMB = 10240,
                    Priority = nextPriority
                };
                _data.Profiles.Add(profile);
                _storage.Save(_data);
                _monitor.UpdateData(_data);
                _watcher.UpdateData(_data);
                _dashboard?.UpdateData(_data);
            }
        });
    }

    // 우선순위 기반 메트릭 적용 (외부에서도 호출 가능)
    public void ApplyRouting()
    {
        var sorted = _data.Profiles
            .Where(p => p.IsEnabled && !p.IsBlocked)
            .OrderBy(p => p.Priority)
            .ToList();

        // 비활성/차단된 프로필은 메트릭 9999
        foreach (var p in _data.Profiles.Where(p => !p.IsEnabled || p.IsBlocked))
            ConnectionWatcherService.SetAdapterMetric(p.AdapterName, 9999);

        // 활성 프로필: P1=10, P2=100, P3=200 ...
        for (int i = 0; i < sorted.Count; i++)
        {
            int metric = i == 0 ? 10 : 100 + i * 100;
            ConnectionWatcherService.SetAdapterMetric(sorted[i].AdapterName, metric);
        }

        var primary = sorted.FirstOrDefault();
        if (primary != null)
            _dashboard?.SetActiveAdapter(primary.DisplayName);
    }

    private void OnWifiInternetStatusChanged(bool isOk)
    {
        Dispatcher.Invoke(() =>
        {
            _dashboard?.SetInternetStatus(isOk);

            var sorted = _data.Profiles
                .Where(p => p.IsEnabled && !p.IsBlocked)
                .OrderBy(p => p.Priority)
                .ToList();

            if (!isOk)
            {
                // 우선순위 1번 인터넷 실패 → 다음 순위로 전환
                for (int i = 0; i < sorted.Count; i++)
                {
                    int metric = i == 0 ? 9999 : (i == 1 ? 10 : 100 + i * 100);
                    ConnectionWatcherService.SetAdapterMetric(sorted[i].AdapterName, metric);
                }

                var fallback = sorted.Count > 1 ? sorted[1] : null;
                if (fallback != null)
                {
                    _dashboard?.SetActiveAdapter(fallback.DisplayName + " (대체)");
                    _trayIcon?.ShowBalloonTip(
                        "DataLimiter",
                        $"P1 인터넷 끊김 → {fallback.DisplayName}(P2)으로 전환",
                        BalloonIcon.Info);
                }
            }
            else
            {
                // 복구 → 우선순위 기반 메트릭 재적용
                ApplyRouting();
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
