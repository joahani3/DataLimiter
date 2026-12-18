using System.Windows;
using DataLimiter.Models;
using DataLimiter.Services;

namespace DataLimiter.Windows;

public partial class ProfileEditWindow : Window
{
    private readonly ConnectionProfile _profile;
    private readonly DataStorageService _storage;
    private readonly AppData _data;

    public ProfileEditWindow(ConnectionProfile profile, AppData data, DataStorageService storage)
    {
        InitializeComponent();
        _profile = profile;
        _data = data;
        _storage = storage;

        TitleText.Text = $"편집: {profile.DisplayName}";
        NameBox.Text = profile.DisplayName;
        LimitBox.Text = profile.IsUnlimited ? "10" : (profile.MonthlyLimitMB / 1024.0).ToString("F0");
        UnlimitedCheck.IsChecked = profile.IsUnlimited;
        PastUsageBox.Text = profile.GetCurrentMonthPastUsageMB().ToString();
        AutoBlockCheck.IsChecked = profile.AutoBlockOnLimit;

        bool useGlobal = profile.CustomWarning1Percent == null;
        UseGlobalThresholdCheck.IsChecked = useGlobal;
        Warn1Box.Text = (profile.CustomWarning1Percent ?? data.Settings.Warning1Percent).ToString();
        Warn2Box.Text = (profile.CustomWarning2Percent ?? data.Settings.Warning2Percent).ToString();
        ThresholdPanel.IsEnabled = !useGlobal;

        UpdateLimitBoxEnabled();

        MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
    }

    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        try { DragMove(); } catch { }
    }

    private void UnlimitedCheck_Changed(object sender, RoutedEventArgs e) => UpdateLimitBoxEnabled();

    private void UpdateLimitBoxEnabled()
    {
        LimitBox.IsEnabled = UnlimitedCheck.IsChecked != true;
        LimitBox.Opacity = LimitBox.IsEnabled ? 1.0 : 0.4;
    }

    private void GlobalThreshold_Changed(object sender, RoutedEventArgs e)
    {
        ThresholdPanel.IsEnabled = UseGlobalThresholdCheck.IsChecked != true;
        ThresholdPanel.Opacity = ThresholdPanel.IsEnabled ? 1.0 : 0.4;
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrEmpty(name)) { MessageBox.Show("표시 이름을 입력하세요."); return; }

        bool unlimited = UnlimitedCheck.IsChecked == true;
        double limitGB = 0;
        if (!unlimited)
        {
            if (!double.TryParse(LimitBox.Text, out limitGB) || limitGB <= 0)
            { MessageBox.Show("올바른 한도(GB)를 입력하세요."); return; }
        }

        long.TryParse(PastUsageBox.Text, out var pastMB);

        _profile.DisplayName = name;
        _profile.MonthlyLimitMB = unlimited ? 0 : (long)(limitGB * 1024);
        _profile.SetCurrentMonthPastUsageMB(pastMB);
        _profile.AutoBlockOnLimit = AutoBlockCheck.IsChecked == true;

        if (UseGlobalThresholdCheck.IsChecked == true)
        {
            _profile.CustomWarning1Percent = null;
            _profile.CustomWarning2Percent = null;
        }
        else
        {
            if (int.TryParse(Warn1Box.Text, out var w1)) _profile.CustomWarning1Percent = w1;
            if (int.TryParse(Warn2Box.Text, out var w2)) _profile.CustomWarning2Percent = w2;
        }

        _storage.Save(_data);
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e) => Close();
}
