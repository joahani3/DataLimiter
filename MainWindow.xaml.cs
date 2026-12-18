using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DataLimiter.Models;
using DataLimiter.Services;
using DataLimiter.Windows;

namespace DataLimiter;

public partial class MainWindow : Window
{
    private AppData _data;
    private readonly DataStorageService _storage;
    private readonly NetworkMonitorService _monitor;
    private readonly DispatcherTimer _uiTimer;

    public MainWindow(AppData data, DataStorageService storage, NetworkMonitorService monitor)
    {
        InitializeComponent();
        _data = data;
        _storage = storage;
        _monitor = monitor;

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _uiTimer.Tick += (s, e) => RefreshUI();
        _uiTimer.Start();

        RefreshUI();
    }

    public void UpdateData(AppData data)
    {
        _data = data;
        RefreshUI();
    }

    public void RefreshUI()
    {
        RebuildCards();
        UpdateStatusBar();
        LastUpdateText.Text = $"마지막 업데이트: {DateTime.Now:HH:mm:ss}";
    }

    private void RebuildCards()
    {
        // Remove old cards (keep EmptyState)
        var toRemove = ProfilesPanel.Children.OfType<Border>()
            .Where(b => b != EmptyState).ToList();
        foreach (var b in toRemove) ProfilesPanel.Children.Remove(b);

        if (_data.Profiles.Count == 0)
        {
            EmptyState.Visibility = Visibility.Visible;
            return;
        }
        EmptyState.Visibility = Visibility.Collapsed;

        foreach (var profile in _data.Profiles)
        {
            var card = BuildProfileCard(profile);
            ProfilesPanel.Children.Insert(0, card);
        }
    }

    private static HashSet<string> GetConnectedAdapterNames()
    {
        // Up 상태이거나 IP 주소가 할당된 어댑터를 연결 중으로 판단
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(i => i.OperationalStatus == OperationalStatus.Up
                     || i.OperationalStatus == OperationalStatus.Unknown)
            .Where(i => i.NetworkInterfaceType != NetworkInterfaceType.Loopback
                     && i.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
            .Where(i =>
            {
                try { return i.GetIPProperties().UnicastAddresses.Count > 0; }
                catch { return false; }
            })
            .Select(i => i.Name)
            .ToHashSet();
    }

    private Border BuildProfileCard(ConnectionProfile profile)
    {
        var pct = Math.Min(100, profile.GetUsagePercent());
        var speedBytes = _monitor.GetCurrentSpeedBytes(profile.AdapterName);
        var connectedAdapters = GetConnectedAdapterNames();
        var isConnected = connectedAdapters.Contains(profile.AdapterName) && !profile.IsBlocked;

        var barColor = pct >= 100 ? "#EF4444" : pct >= 90 ? "#F59E0B" : pct >= 80 ? "#F97316" : "#6D28D9";
        var typeColor = profile.Type == ConnectionType.WiFi ? "#1D4ED8" : "#065F46";
        var typeIcon = profile.Type == ConnectionType.WiFi ? "📶" : "📱";
        var typeText = profile.Type == ConnectionType.WiFi ? "WiFi" : "USB";

        var card = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                isConnected ? "#1E1A2E" : "#1A1A2E")),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(20),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                profile.IsBlocked ? "#EF4444" :
                isConnected ? "#6D28D9" : "#2D2D4E"))
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Row 0: Header
        var header = new StackPanel { Orientation = Orientation.Horizontal };
        header.Children.Add(new TextBlock { Text = typeIcon, FontSize = 20, Margin = new Thickness(0, 0, 10, 0) });
        header.Children.Add(new TextBlock
        {
            Text = profile.DisplayName,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")),
            FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        });
        var typeBadge = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(typeColor)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        typeBadge.Child = new TextBlock
        {
            Text = typeText, Foreground = Brushes.White, FontSize = 10, FontWeight = FontWeights.Bold
        };
        header.Children.Add(typeBadge);

        // 연결 상태 배지
        if (profile.IsBlocked)
        {
            var blockedBadge = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7F1D1D")),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            blockedBadge.Child = new TextBlock
            {
                Text = "차단됨", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5")),
                FontSize = 10, FontWeight = FontWeights.Bold
            };
            header.Children.Add(blockedBadge);
        }
        else if (isConnected)
        {
            var activeBadge = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#14532D")),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var dotPanel = new StackPanel { Orientation = Orientation.Horizontal };
            dotPanel.Children.Add(new Ellipse
            {
                Width = 6, Height = 6, Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ADE80")),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0)
            });
            dotPanel.Children.Add(new TextBlock
            {
                Text = "연결 중", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4ADE80")),
                FontSize = 10, FontWeight = FontWeights.Bold
            });
            activeBadge.Child = dotPanel;
            header.Children.Add(activeBadge);
        }
        else
        {
            var offBadge = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B")),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            offBadge.Child = new TextBlock
            {
                Text = "미연결", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")),
                FontSize = 10
            };
            header.Children.Add(offBadge);
        }

        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        // Row 0 right: speed
        var speedText = new TextBlock
        {
            Text = FormatSpeed(speedBytes),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6D28D9")),
            FontSize = 12, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetRow(speedText, 0); Grid.SetColumn(speedText, 1);
        grid.Children.Add(speedText);

        // Row 1: Adapter name
        var adapterLabel = new TextBlock
        {
            Text = profile.AdapterName,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#475569")),
            FontSize = 11, Margin = new Thickness(0, 6, 0, 10)
        };
        Grid.SetRow(adapterLabel, 1); Grid.SetColumnSpan(adapterLabel, 2);
        grid.Children.Add(adapterLabel);

        // Row 2: Progress bar
        var progressBg = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F0F1A")),
            CornerRadius = new CornerRadius(4),
            Height = 10,
            Margin = new Thickness(0, 0, 0, 8)
        };
        var progressFill = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(barColor)),
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = double.NaN
        };

        // Use a Grid to overlay the fill on the background
        var progressGrid = new Grid();
        progressGrid.Children.Add(progressBg);
        var fillBorder = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(barColor)),
            CornerRadius = new CornerRadius(4),
            Height = 10,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        fillBorder.Loaded += (s, e) =>
        {
            if (progressGrid.ActualWidth > 0)
                fillBorder.Width = progressGrid.ActualWidth * pct / 100.0;
        };
        progressGrid.SizeChanged += (s, e) =>
        {
            fillBorder.Width = e.NewSize.Width * pct / 100.0;
        };
        progressGrid.Children.Add(fillBorder);

        Grid.SetRow(progressGrid, 2); Grid.SetColumnSpan(progressGrid, 2);
        grid.Children.Add(progressGrid);

        // Row 3: Usage text + percent + unblock button
        var usagePanel = new StackPanel { Orientation = Orientation.Horizontal };
        usagePanel.Children.Add(new TextBlock
        {
            Text = profile.GetUsageText(),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8")),
            FontSize = 12
        });
        usagePanel.Children.Add(new TextBlock
        {
            Text = $"  ({pct:F1}%)",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(barColor)),
            FontSize = 12, FontWeight = FontWeights.SemiBold
        });
        Grid.SetRow(usagePanel, 3);
        grid.Children.Add(usagePanel);

        // Unblock button
        if (profile.IsBlocked)
        {
            var unblockBtn = new Button
            {
                Content = "차단 해제",
                Tag = profile.Id,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5")),
                FontSize = 11,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            unblockBtn.Template = CreateButtonTemplate("#7F1D1D", "#991B1B");
            unblockBtn.Click += UnblockButton_Click;
            Grid.SetRow(unblockBtn, 3); Grid.SetColumn(unblockBtn, 1);
            grid.Children.Add(unblockBtn);
        }

        card.Child = grid;
        return card;
    }

    private ControlTemplate CreateButtonTemplate(string bg, string hover)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new SolidColorBrush((Color)ColorConverter.ConvertFromString(bg)));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.PaddingProperty, new Thickness(10, 4, 10, 4));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        border.AppendChild(cp);
        template.VisualTree = border;
        return template;
    }

    private void UnblockButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var profile = _data.Profiles.FirstOrDefault(p => p.Id == id);
            if (profile == null) return;

            var result = MessageBox.Show(
                $"'{profile.DisplayName}' 차단을 해제하고 한도를 초기화하시겠습니까?",
                "차단 해제", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result == MessageBoxResult.Yes)
            {
                profile.IsBlocked = false;
                ConnectionWatcherService.SetAdapterEnabled(profile.AdapterName, true);
                var key = DateTime.Now.ToString("yyyy-MM");
                profile.MonthlyUsageBytes[key] = 0;
                _storage.Save(_data);
                RefreshUI();
            }
        }
    }

    private void UpdateStatusBar()
    {
        long totalBytes = _data.Profiles.Sum(p => p.GetCurrentMonthUsageBytes());
        TotalUsageText.Text = FormatBytes(totalBytes);
    }

    public void SetInternetStatus(bool ok)
    {
        Dispatcher.Invoke(() =>
        {
            InternetDot.Fill = ok
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
            InternetStatusText.Text = ok ? "연결됨" : "끊김";
            InternetStatusText.Foreground = ok
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));
        });
    }

    public void SetActiveAdapter(string name)
    {
        Dispatcher.Invoke(() =>
        {
            ActiveAdapterText.Text = name;
            ActiveConnectionText.Text = string.IsNullOrEmpty(name) ? "대기 중" : name;
        });
    }

    private static string FormatSpeed(long bytesPerSec)
    {
        if (bytesPerSec >= 1024 * 1024)
            return $"↕ {bytesPerSec / 1024.0 / 1024:F1} MB/s";
        if (bytesPerSec >= 1024)
            return $"↕ {bytesPerSec / 1024.0:F0} KB/s";
        return bytesPerSec > 0 ? $"↕ {bytesPerSec} B/s" : "";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return $"{bytes / 1024.0 / 1024 / 1024:F2} GB";
        if (bytes >= 1024 * 1024)
            return $"{bytes / 1024.0 / 1024:F0} MB";
        return $"{bytes / 1024.0:F0} KB";
    }

    private void TitleBar_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try { DragMove(); } catch { }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => Hide();

    private void ExitAppButton_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "DataLimiter를 완전히 종료하시겠습니까?\n(종료 시 데이터 모니터링이 중단됩니다)",
            "앱 종료", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
            ((App)Application.Current).RequestExit();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow(_data, _storage);
        if (win.ShowDialog() == true)
        {
            _monitor.UpdateData(_data);
            RefreshUI();
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => RefreshUI();
}
