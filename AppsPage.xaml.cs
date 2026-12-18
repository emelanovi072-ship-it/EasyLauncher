using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Launcher;

public sealed partial class AppsPage : Page
{
    public AppsPage()
    {
        InitializeComponent();
        UpdateEmpty();
    }

    public System.Collections.ObjectModel.ObservableCollection<PinnedApp> Apps => App.Config.Apps;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        App.Config.Apps.CollectionChanged += AppsChanged;
        UpdateEmpty();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.Config.Apps.CollectionChanged -= AppsChanged;
    }

    void AppsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) =>
        UpdateEmpty();

    void UpdateEmpty() =>
        EmptyText.Visibility = App.Config.Apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    PinnedApp Find(object sender) =>
        App.Config.Apps.First(a => a.Id == (Guid)((FrameworkElement)sender).Tag);

    async void Add_Click(object sender, RoutedEventArgs e) => await App.Window!.EditAsync(null);

    void Launch_Click(object sender, RoutedEventArgs e)
    {
        var app = Find(sender);
        try
        {
            Launch.Start(app.Path, app.Arguments, app.WorkingDirectory, app.RunAsAdmin);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            App.Tray?.Notify(app.Name, ex.Message);
        }
    }

    async void Edit_Click(object sender, RoutedEventArgs e) => await App.Window!.EditAsync(Find(sender));

    async void Delete_Click(object sender, RoutedEventArgs e) => await App.Window!.DeleteAsync(Find(sender));
}
