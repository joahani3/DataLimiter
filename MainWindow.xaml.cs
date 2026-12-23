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

    private string _statsSelectedMonth = DateTime.Now.ToString("yyyy-MM");
    private bool _statsShowMonthly = true;

    static readonly string[] ProfileColors =
        { "#8B5CF6", "#38BDF8", "#34D399", "#FBBF24", "#F87171", "#A78BFA", "#FB923C" };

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

    private readonly Dictionary<string, DateTime> _lastTraffic = new();

    // 최근 10초 내 송수신이 있었던 연결만 타일로 표시: "연결 - 데이터량"
    private void UpdateActiveTiles()
    {
        var now = DateTime.Now;
        var ssids = WifiSsidService.GetAll();
        var connected = GetConnectedAdapterNames();
        var active = new List<(ConnectionProfile p, long speed)>();
        foreach (var p in _data.Profiles.OrderBy(p => p.Priority))
        {
            if (p.IsBlocked || !connected.Contains(p.AdapterName)) continue;
            var ssid = p.Type == ConnectionType.WiFi && ssids.TryGetValue(p.AdapterName, out var s) ? s : "";
            if (!p.Matches(p.AdapterName, ssid)) continue;

            var speed = _monitor.GetCurrentSpeedBytes(p.AdapterName);
            if (speed > 0) _lastTraffic[p.Id] = now;
            if (_lastTraffic.TryGetValue(p.Id, out var t) && (now - t).TotalSeconds <= 10)
                active.Add((p, speed));
        }

        ActiveTilesPanel.Children.Clear();
        ActiveTilesBar.Visibility = active.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (p, speed) in active)
        {
            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = $"{p.DisplayName} - {p.GetUsageText()}",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")),
                FontSize = 12, FontWeight = FontWeights.SemiBold
            });
            text.Children.Add(new TextBlock
            {
                Text = FormatSpeed(speed),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A78BFA")),
                FontSize = 10
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Ellipse
            {
                Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#10B981"))
            });
            row.Children.Add(text);
            ActiveTilesPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2050")),
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7C3AED")),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 8),
                Child = row
            });
        }
    }

    public void RefreshUI()
    {
        UpdateActiveTiles();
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

        // 우선순위 순으로 정렬
        var sorted = _data.Profiles.OrderBy(p => p.Priority).ToList();
        foreach (var profile in sorted)
        {
            var card = BuildProfileCard(profile);
            ProfilesPanel.Children.Add(card);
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
        var isConnected = connectedAdapters.Contains(profile.AdapterName) && !profile.IsBlocked
            && (profile.Type != ConnectionType.WiFi
                || (!string.IsNullOrEmpty(profile.Ssid)
                    && WifiSsidService.GetSsid(profile.AdapterName) == profile.Ssid));

        var barColor = pct >= 100 ? "#EF4444" : pct >= 90 ? "#F59E0B" : pct >= 80 ? "#F97316" : "#6D28D9";
        var typeColor = profile.Type == ConnectionType.WiFi ? "#1D4ED8" : "#065F46";
        var typeIcon = profile.Type == ConnectionType.WiFi ? "📶" : "📱";
        var typeText = profile.Type == ConnectionType.WiFi ? "WiFi" : "USB";

        var card = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                isConnected ? "#2A2050" : "#252542")),
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 0, 12),
            Padding = new Thickness(20),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                profile.IsBlocked ? "#EF4444" :
                isConnected ? "#7C3AED" : "#404070"))
        };

        // 카드 메뉴 (⋮ 버튼으로 열림)
        var menu = new ContextMenu
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3D3D6B")),
            BorderThickness = new Thickness(1),
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };
        var menuEdit = new MenuItem
        {
            Header = "✏  프로필 편집", Tag = profile.Id,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E2E8F0")),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E"))
        };
        menuEdit.Click += ProfileEdit_Click;
        menu.Items.Add(menuEdit);

        if (profile.Type == ConnectionType.WiFi && !string.IsNullOrEmpty(profile.Ssid))
        {
            var menuConnect = new MenuItem
            {
                Header = "📶  WiFi 연결", Tag = profile.Id,
                IsEnabled = !isConnected,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                    isConnected ? "#4A4A70" : "#E2E8F0")),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E"))
            };
            menuConnect.Click += WifiConnect_Click;
            menu.Items.Add(menuConnect);
        }

        // 우선순위 이동 — 메뉴 안에서 처리
        var sortedProfilesForMenu = _data.Profiles.OrderBy(p => p.Priority).ToList();
        var rankForMenu = sortedProfilesForMenu.IndexOf(profile) + 1;

        menu.Items.Add(new Separator
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2D2D50"))
        });

        var menuUp = new MenuItem
        {
            Header = "▲  순위 올리기", Tag = profile.Id, IsEnabled = rankForMenu > 1,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                rankForMenu > 1 ? "#A5B4FC" : "#4A4A70")),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E"))
        };
        menuUp.Click += PriorityUp_Click;
        menu.Items.Add(menuUp);

        var menuDown = new MenuItem
        {
            Header = "▼  순위 내리기", Tag = profile.Id,
            IsEnabled = rankForMenu < sortedProfilesForMenu.Count,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                rankForMenu < sortedProfilesForMenu.Count ? "#A5B4FC" : "#4A4A70")),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A2E"))
        };
        menuDown.Click += PriorityDown_Click;
        menu.Items.Add(menuDown);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Row 0: Header
        var header = new StackPanel { Orientation = Orientation.Horizontal };

        // 우선순위 배지
        var sortedProfiles = _data.Profiles.OrderBy(p => p.Priority).ToList();
        var priorityRank = sortedProfiles.IndexOf(profile) + 1;
        var priBadge = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3A3A70")),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        priBadge.Child = new TextBlock
        {
            Text = $"P{priorityRank}", Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A5B4FC")),
            FontSize = 10, FontWeight = FontWeights.Bold
        };
        header.Children.Add(priBadge);

        header.Children.Add(new TextBlock { Text = typeIcon, FontSize = 20, Margin = new Thickness(0, 0, 10, 0) });
        header.Children.Add(new TextBlock
        {
            Text = profile.DisplayName,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F0F0FF")),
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

        // Row 0 right: speed + ⋮ 메뉴 버튼
        var row0Right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        row0Right.Children.Add(new TextBlock
        {
            Text = FormatSpeed(speedBytes),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6D28D9")),
            FontSize = 12, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        });
        var menuBtn = new Button
        {
            Content = "⋮", Width = 24, Height = 24, FontSize = 14,
            Cursor = System.Windows.Input.Cursors.Hand,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8888BB")),
            VerticalAlignment = VerticalAlignment.Center
        };
        menuBtn.Template = CreateButtonTemplate("#2A2A50", "#3A3A70");
        menuBtn.Click += (s, e) =>
        {
            menu.PlacementTarget = menuBtn;
            menu.IsOpen = true;
        };
        row0Right.Children.Add(menuBtn);
        Grid.SetRow(row0Right, 0); Grid.SetColumn(row0Right, 1);
        grid.Children.Add(row0Right);

        // Row 1: Adapter name
        var adapterLabel = new TextBlock
        {
            Text = string.IsNullOrEmpty(profile.Ssid) ? profile.AdapterName : $"{profile.AdapterName} · {profile.Ssid}",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7070A0")),
            FontSize = 11, Margin = new Thickness(0, 6, 0, 10)
        };
        Grid.SetRow(adapterLabel, 1); Grid.SetColumnSpan(adapterLabel, 2);
        grid.Children.Add(adapterLabel);

        // Row 2: Progress bar
        var progressBg = new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A38")),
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
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B0B0D8")),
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

        // Col 1 Row 0-3: 켜기/끄기 + 차단 해제 (▲▼ 은 ⋮ 메뉴로 이동)
        var rightPanel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        // 켜기/끄기 토글
        var toggleBtn = new Button
        {
            Content = profile.IsEnabled ? "켜짐" : "꺼짐",
            Tag = profile.Id,
            Width = 46, Height = 24,
            FontSize = 10,
            Cursor = System.Windows.Input.Cursors.Hand,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                profile.IsEnabled ? "#4ADE80" : "#64748B")),
            Margin = new Thickness(0, 2, 0, 0)
        };
        toggleBtn.Template = CreateButtonTemplate(
            profile.IsEnabled ? "#14532D" : "#1E293B",
            profile.IsEnabled ? "#166534" : "#2D3748");
        toggleBtn.Click += ToggleProfile_Click;
        rightPanel.Children.Add(toggleBtn);

        if (profile.IsBlocked)
        {
            var unblockBtn = new Button
            {
                Content = "차단해제", Tag = profile.Id, Margin = new Thickness(0, 4, 0, 0),
                Width = 56, Height = 24,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FCA5A5")),
                FontSize = 10, Cursor = System.Windows.Input.Cursors.Hand
            };
            unblockBtn.Template = CreateButtonTemplate("#7F1D1D", "#991B1B");
            unblockBtn.Click += UnblockButton_Click;
            rightPanel.Children.Add(unblockBtn);
        }

        Grid.SetRow(rightPanel, 0); Grid.SetColumn(rightPanel, 1); Grid.SetRowSpan(rightPanel, 4);
        grid.Children.Add(rightPanel);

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

    private void ProfileEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is string id)
        {
            var profile = _data.Profiles.FirstOrDefault(p => p.Id == id);
            if (profile == null) return;
            var win = new Windows.ProfileEditWindow(profile, _data, _storage) { Owner = this };
            if (win.ShowDialog() == true)
            {
                _monitor.UpdateData(_data);
                RefreshUI();
            }
        }
    }

    private void ToggleProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string id)
        {
            var profile = _data.Profiles.FirstOrDefault(p => p.Id == id);
            if (profile == null) return;
            profile.IsEnabled = !profile.IsEnabled;
            _storage.Save(_data);
            // 라우팅 재적용 (켜짐이면 적절한 메트릭 할당, 꺼짐이면 9999)
            ((App)System.Windows.Application.Current).ApplyRouting();
            RefreshUI();
        }
    }

    private async void WifiConnect_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.Tag is not string id) return;
        var profile = _data.Profiles.FirstOrDefault(p => p.Id == id);
        if (profile == null) return;

        if (profile.IsBlocked)
        {
            MessageBox.Show($"'{profile.Ssid}'는 한도 초과로 차단된 상태입니다.\n차단 해제 후 연결하세요.", "WiFi 연결");
            return;
        }

        ActiveConnectionText.Text = $"{profile.Ssid} 연결 중...";
        var (ok, msg) = await Task.Run(() => ConnectionWatcherService.ConnectWifi(profile.AdapterName, profile.Ssid));
        if (!ok)
        {
            MessageBox.Show(
                $"'{profile.Ssid}' 연결에 실패했습니다.\n\n{msg}\n\n" +
                "※ 해당 WiFi가 신호 범위 안에 있어야 하고, Windows에 이 SSID의 WiFi 프로필(비밀번호 저장)이 있어야 합니다.",
                "WiFi 연결", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshUI();
    }

    private void PriorityUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string id)
        {
            EnsureUniquePriorities();
            var sorted = _data.Profiles.OrderBy(p => p.Priority).ToList();
            var idx = sorted.FindIndex(p => p.Id == id);
            if (idx <= 0) return;
            (sorted[idx].Priority, sorted[idx - 1].Priority) = (sorted[idx - 1].Priority, sorted[idx].Priority);
            _storage.Save(_data);
            ((App)System.Windows.Application.Current).ApplyRouting();
            RefreshUI();
        }
    }

    private void PriorityDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el && el.Tag is string id)
        {
            EnsureUniquePriorities();
            var sorted = _data.Profiles.OrderBy(p => p.Priority).ToList();
            var idx = sorted.FindIndex(p => p.Id == id);
            if (idx < 0 || idx >= sorted.Count - 1) return;
            (sorted[idx].Priority, sorted[idx + 1].Priority) = (sorted[idx + 1].Priority, sorted[idx].Priority);
            _storage.Save(_data);
            ((App)System.Windows.Application.Current).ApplyRouting();
            RefreshUI();
        }
    }

    private void EnsureUniquePriorities()
    {
        // 중복 Priority가 있으면 현재 순서 기반으로 재할당
        var sorted = _data.Profiles.OrderBy(p => p.Priority).ToList();
        for (int i = 0; i < sorted.Count; i++)
            sorted[i].Priority = i + 1;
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
                ConnectionWatcherService.UnblockProfile(profile);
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

    // ── 탭 전환 ──────────────────────────────────────────────────
    private void TabDashboard_Click(object sender, RoutedEventArgs e)
    {
        DashboardView.Visibility = Visibility.Visible;
        StatusBar.Visibility = Visibility.Visible;
        StatsView.Visibility = Visibility.Collapsed;
        TabDashboardBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6D28D9"));
        TabDashboardBtn.Foreground = Brushes.White;
        TabStatsBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1E38"));
        TabStatsBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8888BB"));
    }

    private void TabStats_Click(object sender, RoutedEventArgs e)
    {
        DashboardView.Visibility = Visibility.Collapsed;
        StatusBar.Visibility = Visibility.Collapsed;
        StatsView.Visibility = Visibility.Visible;
        TabStatsBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#6D28D9"));
        TabStatsBtn.Foreground = Brushes.White;
        TabDashboardBtn.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E1E38"));
        TabDashboardBtn.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#8888BB"));
        BuildStatsPanel();
    }

    // ── 통계 패널 ─────────────────────────────────────────────────
    private void BuildStatsPanel()
    {
        StatsPanel.Children.Clear();
        var profiles = _data.Profiles;

        if (profiles.Count == 0)
        {
            StatsPanel.Children.Add(MakeNoDataLabel("등록된 프로필이 없습니다"));
            return;
        }

        // 서브탭
        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        var monthlyBtn = MakeStatsTabBtn("📊  월별", _statsShowMonthly);
        var dailyBtn   = MakeStatsTabBtn("📅  일별", !_statsShowMonthly);
        monthlyBtn.Click += (s, e) => { _statsShowMonthly = true;  BuildStatsPanel(); };
        dailyBtn.Click   += (s, e) => { _statsShowMonthly = false; BuildStatsPanel(); };
        tabRow.Children.Add(monthlyBtn);
        tabRow.Children.Add(dailyBtn);
        StatsPanel.Children.Add(tabRow);

        if (_statsShowMonthly) BuildMonthlyContent(profiles);
        else                   BuildDailyContent(profiles);
    }

    private void BuildMonthlyContent(List<ConnectionProfile> profiles)
    {
        // 최근 12개월 수집
        var allMonths = new HashSet<string>();
        foreach (var p in profiles)
            foreach (var k in p.MonthlyUsageBytes.Keys) allMonths.Add(k);
        var months = allMonths.OrderBy(m => m).TakeLast(12).ToList();

        if (months.Count == 0) { StatsPanel.Children.Add(MakeNoDataLabel("아직 월별 데이터가 없습니다")); return; }

        // 범례
        StatsPanel.Children.Add(MakeLegend(profiles));

        // 바 차트
        var series = profiles.Select((p, i) =>
            (p.DisplayName, ProfileColors[i % ProfileColors.Length],
             months.Select(m =>
             {
                 long t = p.MonthlyUsageBytes.TryGetValue(m, out var v) ? v : 0;
                 long past = p.PastUsageMBByMonth.TryGetValue(m, out var pb) ? pb * 1024L * 1024L : 0;
                 return (double)(t + past);
             }).ToArray())
        ).ToList();

        var xLabels = months.Select(m =>
        {
            var p = m.Split('-');
            return $"{p[0]}\n{int.Parse(p[1])}월";
        }).ToList();

        StatsPanel.Children.Add(BuildBarChart(xLabels, series, stacked: false, barW: 18));

        // 요약 테이블
        StatsPanel.Children.Add(MakeSectionTitle("월별 상세"));
        StatsPanel.Children.Add(BuildMonthTable(months, profiles));
    }

    private void BuildDailyContent(List<ConnectionProfile> profiles)
    {
        // 월 선택기
        var selDate = DateTime.ParseExact(_statsSelectedMonth, "yyyy-MM",
            System.Globalization.CultureInfo.InvariantCulture);
        var selectorRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14)
        };
        var prevBtn = MakeNavBtn("◀");
        prevBtn.Click += (s, e) =>
        {
            _statsSelectedMonth = selDate.AddMonths(-1).ToString("yyyy-MM");
            BuildStatsPanel();
        };
        var monthLabel = new TextBlock
        {
            Text = $"{selDate.Year}년 {selDate.Month}월",
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E0E0FF")),
            FontSize = 15, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 16, 0)
        };
        var nextBtn = MakeNavBtn("▶");
        bool isCurrentMonth = _statsSelectedMonth == DateTime.Now.ToString("yyyy-MM");
        nextBtn.IsEnabled = !isCurrentMonth;
        nextBtn.Opacity = isCurrentMonth ? 0.3 : 1;
        nextBtn.Click += (s, e) =>
        {
            _statsSelectedMonth = selDate.AddMonths(1).ToString("yyyy-MM");
            BuildStatsPanel();
        };
        selectorRow.Children.Add(prevBtn);
        selectorRow.Children.Add(monthLabel);
        selectorRow.Children.Add(nextBtn);
        StatsPanel.Children.Add(selectorRow);

        // 범례
        StatsPanel.Children.Add(MakeLegend(profiles));

        // 일별 바 차트
        int daysInMonth = DateTime.DaysInMonth(selDate.Year, selDate.Month);
        var dayKeys = Enumerable.Range(1, daysInMonth)
            .Select(d => $"{_statsSelectedMonth}-{d:D2}").ToList();
        var xLabels = Enumerable.Range(1, daysInMonth)
            .Select(d => d % 5 == 1 ? d.ToString() : "").ToList();

        var series = profiles.Select((p, i) =>
            (p.DisplayName, ProfileColors[i % ProfileColors.Length],
             dayKeys.Select(k => (double)(p.DailyUsageBytes.TryGetValue(k, out var v) ? v : 0)).ToArray())
        ).ToList();

        bool hasData = series.Any(s => s.Item3.Any(v => v > 0));
        if (!hasData)
            StatsPanel.Children.Add(MakeNoDataLabel("이 달의 일별 데이터가 없습니다"));
        else
            StatsPanel.Children.Add(BuildBarChart(xLabels, series, stacked: true, barW: 14));

        // 월 합계 요약
        StatsPanel.Children.Add(MakeSectionTitle("프로필별 월 합계"));
        var summaryPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        long grandTotal = 0;
        for (int i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            long total = dayKeys.Sum(k => p.DailyUsageBytes.TryGetValue(k, out var v) ? v : 0);
            grandTotal += total;
            summaryPanel.Children.Add(MakeSummaryRow(
                p.DisplayName, total, ProfileColors[i % ProfileColors.Length]));
        }
        if (profiles.Count > 1)
            summaryPanel.Children.Add(MakeSummaryRow("합계", grandTotal, "#FFFFFF"));
        StatsPanel.Children.Add(summaryPanel);
    }

    // ── 차트 엔진 ─────────────────────────────────────────────────
    private UIElement BuildBarChart(
        List<string> xLabels,
        List<(string name, string color, double[] values)> series,
        bool stacked, double barW = 16)
    {
        const double chartH = 180;
        const double leftPad = 52;
        const double bottomPad = 36;
        int n = xLabels.Count;
        int ns = series.Count;

        double groupW = stacked ? barW + 10 : ns * (barW + 3) + 8;
        double totalW = leftPad + n * groupW + 20;

        // 최대값
        double maxVal = stacked
            ? Enumerable.Range(0, n).Select(i => series.Sum(s => s.values[i])).Max()
            : series.SelectMany(s => s.values).Max();
        if (maxVal <= 0) maxVal = 1;

        // 단위 결정
        bool useGB = maxVal >= 500 * 1024 * 1024;
        double unitDiv = useGB ? 1024.0 * 1024.0 * 1024.0 : 1024.0 * 1024.0;
        string unitLabel = useGB ? "GB" : "MB";

        var canvas = new System.Windows.Controls.Canvas
        {
            Width = totalW, Height = chartH + bottomPad,
            Background = Brushes.Transparent
        };

        // 그리드 라인 + Y축 레이블 (5단계)
        for (int g = 0; g <= 4; g++)
        {
            double ratio = g / 4.0;
            double y = chartH * (1 - ratio);
            double val = maxVal * ratio / unitDiv;

            var line = new System.Windows.Shapes.Line
            {
                X1 = leftPad, X2 = totalW - 10, Y1 = y, Y2 = y,
                Stroke = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2A50")),
                StrokeThickness = g == 0 ? 1.5 : 1,
                StrokeDashArray = g == 0 ? null : new DoubleCollection { 4, 4 }
            };
            System.Windows.Controls.Canvas.SetLeft(line, 0);
            System.Windows.Controls.Canvas.SetTop(line, y);
            canvas.Children.Add(line);

            var yLabel = new TextBlock
            {
                Text = val >= 10 ? $"{val:F0}{unitLabel}" : $"{val:F1}{unitLabel}",
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5A5A88")),
                FontSize = 9
            };
            System.Windows.Controls.Canvas.SetLeft(yLabel, 0);
            System.Windows.Controls.Canvas.SetTop(yLabel, y - 8);
            canvas.Children.Add(yLabel);
        }

        // 바 그리기
        for (int i = 0; i < n; i++)
        {
            double groupX = leftPad + i * groupW;

            if (stacked)
            {
                double stackTop = chartH;
                for (int s = 0; s < ns; s++)
                {
                    double bh = Math.Max(0, series[s].values[i] / maxVal * chartH);
                    if (bh < 1) continue;
                    var rect = new System.Windows.Shapes.Rectangle
                    {
                        Width = barW, Height = bh, RadiusX = 2, RadiusY = 2,
                        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(series[s].color))
                    };
                    System.Windows.Controls.Canvas.SetLeft(rect, groupX + 5);
                    System.Windows.Controls.Canvas.SetTop(rect, stackTop - bh);
                    canvas.Children.Add(rect);

                    // 값 레이블 (5MB 이상만)
                    if (bh > 14 && series[s].values[i] / unitDiv >= 0.5)
                    {
                        double v = series[s].values[i] / unitDiv;
                        var vLabel = new TextBlock
                        {
                            Text = $"{v:F0}",
                            Foreground = Brushes.White, FontSize = 8,
                            HorizontalAlignment = HorizontalAlignment.Center
                        };
                        System.Windows.Controls.Canvas.SetLeft(vLabel, groupX + 4);
                        System.Windows.Controls.Canvas.SetTop(vLabel, stackTop - bh + 2);
                        canvas.Children.Add(vLabel);
                    }
                    stackTop -= bh;
                }
            }
            else
            {
                for (int s = 0; s < ns; s++)
                {
                    double bh = Math.Max(0, series[s].values[i] / maxVal * chartH);
                    if (bh < 1) continue;
                    var rect = new System.Windows.Shapes.Rectangle
                    {
                        Width = barW, Height = bh, RadiusX = 2, RadiusY = 2,
                        Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(series[s].color))
                    };
                    double bx = groupX + s * (barW + 3);
                    System.Windows.Controls.Canvas.SetLeft(rect, bx);
                    System.Windows.Controls.Canvas.SetTop(rect, chartH - bh);
                    canvas.Children.Add(rect);

                    // 바 위 값
                    if (bh > 18)
                    {
                        double v = series[s].values[i] / unitDiv;
                        var vLabel = new TextBlock
                        {
                            Text = v >= 10 ? $"{v:F0}" : $"{v:F1}",
                            Foreground = Brushes.White, FontSize = 8
                        };
                        System.Windows.Controls.Canvas.SetLeft(vLabel, bx);
                        System.Windows.Controls.Canvas.SetTop(vLabel, chartH - bh - 12);
                        canvas.Children.Add(vLabel);
                    }
                }
            }

            // X축 레이블
            if (!string.IsNullOrEmpty(xLabels[i]))
            {
                var xLabel = new TextBlock
                {
                    Text = xLabels[i],
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7070A0")),
                    FontSize = 9, TextAlignment = TextAlignment.Center,
                    Width = groupW
                };
                System.Windows.Controls.Canvas.SetLeft(xLabel, groupX);
                System.Windows.Controls.Canvas.SetTop(xLabel, chartH + 4);
                canvas.Children.Add(xLabel);
            }
        }

        return new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#111126")),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 0, 14),
            Child = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                Content = canvas,
                Height = chartH + bottomPad + 2
            }
        };
    }

    // ── 월별 테이블 ───────────────────────────────────────────────
    private UIElement BuildMonthTable(List<string> months, List<ConnectionProfile> profiles)
    {
        var container = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        // 헤더
        var hdr = MakeTableRow(isHeader: true);
        AddTableCell(hdr, "월", 0, "#8888BB", isHeader: true);
        for (int i = 0; i < profiles.Count; i++)
            AddTableCell(hdr, profiles[i].DisplayName, i + 1, ProfileColors[i % ProfileColors.Length], isHeader: true);
        AddTableCell(hdr, "합계", profiles.Count + 1, "#FFFFFF", isHeader: true);
        container.Children.Add(new Border
        {
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16162A")),
            CornerRadius = new CornerRadius(6, 6, 0, 0),
            Padding = new Thickness(12, 8, 12, 8),
            Child = hdr
        });

        bool alt = false;
        foreach (var month in months.OrderByDescending(m => m))
        {
            var row = MakeTableRow(isHeader: false);
            var parts = month.Split('-');
            bool isCurr = month == DateTime.Now.ToString("yyyy-MM");
            string mLabel = $"{parts[0]}년 {int.Parse(parts[1])}월";
            AddTableCell(row, mLabel, 0, isCurr ? "#A0C8FF" : "#C0C0E8", false);

            long rowTotal = 0;
            for (int i = 0; i < profiles.Count; i++)
            {
                long t = profiles[i].MonthlyUsageBytes.TryGetValue(month, out var v) ? v : 0;
                long past = profiles[i].PastUsageMBByMonth.TryGetValue(month, out var pb) ? pb * 1024L * 1024L : 0;
                long total = t + past;
                rowTotal += total;
                string val = FmtBytes(total);
                AddTableCell(row, val, i + 1, total == 0 ? "#3A3A60" : "#E0E0FF", false);
            }
            AddTableCell(row, FmtBytes(rowTotal), profiles.Count + 1, "#9B72F0", false, bold: true);

            container.Children.Add(new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(alt ? "#1A1A30" : "#1E1E38")),
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 1, 0, 0),
                Child = row
            });
            alt = !alt;
        }

        container.Children.Add(new Border
        {
            Height = 6,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A30")),
            CornerRadius = new CornerRadius(0, 0, 6, 6)
        });
        return container;
    }

    private static Grid MakeTableRow(bool isHeader)
    {
        var g = new Grid();
        // Will add columns dynamically via AddTableCell
        return g;
    }

    private static void AddTableCell(Grid grid, string text, int col, string color,
        bool isHeader, bool bold = false)
    {
        while (grid.ColumnDefinitions.Count <= col)
            grid.ColumnDefinitions.Add(col == 0
                ? new ColumnDefinition { Width = new GridLength(120) }
                : new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tb = new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
            FontSize = isHeader ? 11 : 12,
            FontWeight = (isHeader || bold) ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = col == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right
        };
        Grid.SetColumn(tb, col);
        grid.Children.Add(tb);
    }

    // ── UI 헬퍼 ──────────────────────────────────────────────────
    private UIElement MakeLegend(List<ConnectionProfile> profiles)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 10)
        };
        for (int i = 0; i < profiles.Count; i++)
        {
            var dot = new Border
            {
                Width = 10, Height = 10,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                    ProfileColors[i % ProfileColors.Length])),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var lbl = new TextBlock
            {
                Text = profiles[i].DisplayName,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B0B0D8")),
                FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            row.Children.Add(dot);
            row.Children.Add(lbl);
        }
        return row;
    }

    private UIElement MakeSummaryRow(string name, long bytes, string color)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var nameBlock = new TextBlock
        {
            Text = name,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B0B0D8")),
            FontSize = 12
        };
        var valBlock = new TextBlock
        {
            Text = FmtBytes(bytes),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)),
            FontSize = 12, FontWeight = FontWeights.SemiBold
        };
        Grid.SetColumn(valBlock, 1);
        g.Children.Add(nameBlock);
        g.Children.Add(valBlock);
        return new Border
        {
            Padding = new Thickness(12, 6, 12, 6),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1A1A30")),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 2, 0, 0),
            Child = g
        };
    }

    private Button MakeStatsTabBtn(string text, bool active)
    {
        var btn = new Button
        {
            Content = text,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                active ? "#6D28D9" : "#1E1E38")),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                active ? "#FFFFFF" : "#7070A0")),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(16, 7, 16, 7),
            FontSize = 12, Cursor = System.Windows.Input.Cursors.Hand,
            Margin = new Thickness(0, 0, 6, 0)
        };
        btn.Template = CreateButtonTemplate(
            active ? "#6D28D9" : "#1E1E38",
            active ? "#5B21B6" : "#2A2A50");
        return btn;
    }

    private Button MakeNavBtn(string text)
    {
        var btn = new Button
        {
            Content = text, Width = 30, Height = 30,
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#2A2A50")),
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A0A0D0")),
            BorderThickness = new Thickness(0), FontSize = 14,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        btn.Template = CreateButtonTemplate("#2A2A50", "#3A3A70");
        return btn;
    }

    private static UIElement MakeSectionTitle(string text)
        => new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#7070A0")),
            FontSize = 11, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 4, 0, 6)
        };

    private static UIElement MakeNoDataLabel(string text)
        => new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4A4A70")),
            FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 40, 0, 0)
        };

    private static string FmtBytes(long bytes)
    {
        double gb = bytes / (1024.0 * 1024.0 * 1024.0);
        double mb = bytes / (1024.0 * 1024.0);
        return gb >= 1 ? $"{gb:F2} GB" : $"{mb:F0} MB";
    }
}
