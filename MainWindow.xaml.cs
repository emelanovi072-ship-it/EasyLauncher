using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Launcher;

public sealed partial class MainWindow : Window
{
    bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        try
        {
            SystemBackdrop = new MicaBackdrop();
        }
        catch (Exception)
        {
        }
        AppWindow.Resize(new Windows.Graphics.SizeInt32(980, 680));
        AppWindow.Closing += OnClosing;
        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void ShowFromTray()
    {
        AppWindow.Show();
        Activate();
    }

    public void ExitApp()
    {
        App.Tray?.Dispose();
        _allowClose = true;
        Close();
    }

    public async Task EditAsync(PinnedApp? existing)
    {
        ShowFromTray();
        await WaitForRootAsync();
        if (Content is not FrameworkElement root || root.XamlRoot == null)
            return;

        var dialog = new EditAppDialog(existing);
        dialog.XamlRoot = root.XamlRoot;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        if (existing == null)
        {
            var created = dialog.Create();
            created.RefreshIcon();
            App.Watch(created);
            App.Config.Apps.Add(created);
        }
        else
        {
            dialog.Apply(existing);
            existing.RefreshIcon();
        }

        App.Persist();
    }

    public async Task DeleteAsync(PinnedApp app)
    {
        ShowFromTray();
        await WaitForRootAsync();
        if (Content is not FrameworkElement root || root.XamlRoot == null)
            return;

        var dialog = new ContentDialog
        {
            Title = "Удалить",
            Content = $"Удалить «{app.Name}» из лаунчера?",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = root.XamlRoot,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        App.Config.Apps.Remove(app);
        App.Persist();
    }

    async Task WaitForRootAsync()
    {
        for (var i = 0; i < 30; i++)
        {
            if (Content is FrameworkElement { XamlRoot: not null })
                return;
            var frame = new TaskCompletionSource();
            if (!DispatcherQueue.TryEnqueue(() => frame.TrySetResult()))
                return;
            await frame.Task;
        }
    }

    void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_allowClose)
            return;
        args.Cancel = true;
        sender.Hide();
    }

    void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item)
            return;
        RootFrame.Navigate((item.Tag as string) == "settings" ? typeof(SettingsPage) : typeof(AppsPage));
    }
}
