using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Launcher;

public sealed partial class SettingsPage : Page
{
    bool _ready;

    public SettingsPage()
    {
        InitializeComponent();
        try
        {
            Autostart.IsOn = StartupTask.IsEnabled();
            App.Config.StartWithWindows = Autostart.IsOn;
        }
        catch (Exception ex)
        {
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
        _ready = true;
    }

    void Autostart_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_ready)
            return;

        try
        {
            if (Autostart.IsOn)
                StartupTask.Enable();
            else
                StartupTask.Disable();
            App.Config.StartWithWindows = StartupTask.IsEnabled();
            Store.Save(App.Config);
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            _ready = false;
            Autostart.IsOn = StartupTask.IsEnabled();
            _ready = true;
            ErrorText.Text = ex.Message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
