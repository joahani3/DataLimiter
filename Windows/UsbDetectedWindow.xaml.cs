using System.Windows;
using DataLimiter.Models;

namespace DataLimiter.Windows;

public partial class UsbDetectedWindow : Window
{
    public string AdapterName { get; private set; }
    public string AdapterDescription { get; private set; }
    public bool Registered { get; private set; }
    public string ChosenDisplayName { get; private set; } = "";

    public UsbDetectedWindow(string adapterName, string adapterDescription)
    {
        InitializeComponent();
        AdapterName = adapterName;
        AdapterDescription = adapterDescription;

        AdapterNameText.Text = adapterName;
        AdapterDescText.Text = adapterDescription;
        DeviceNameBox.Text = adapterName;

        PositionWindow();
        MouseLeftButtonDown += (s, e) => DragMove();
    }

    private void PositionWindow()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 16;
        Top = area.Bottom - Height - 16;
    }

    private void RegisterButton_Click(object sender, RoutedEventArgs e)
    {
        ChosenDisplayName = string.IsNullOrWhiteSpace(DeviceNameBox.Text)
            ? AdapterName : DeviceNameBox.Text.Trim();
        Registered = true;
        Close();
    }

    private void IgnoreButton_Click(object sender, RoutedEventArgs e)
    {
        Registered = false;
        Close();
    }
}
