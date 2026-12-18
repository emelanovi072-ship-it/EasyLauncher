using System.Windows.Input;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI.Xaml.Controls;

namespace Launcher;

public sealed class TrayHost : IDisposable
{
    readonly TaskbarIcon _main;
    readonly Dictionary<Guid, TaskbarIcon> _apps = [];
    bool _disposed;

    public TrayHost()
    {
        _main = Create(
            "launcher-main",
            Icons.TrayIcon(Environment.ProcessPath),
            "Лаунчер",
            () => App.Window?.ShowFromTray(),
            Menu("Открыть", () => App.Window?.ShowFromTray(), "Выход", () => App.Window?.ExitApp()));
    }

    public void Rebuild(IReadOnlyList<PinnedApp> apps)
    {
        foreach (var icon in _apps.Values)
            icon.Dispose();
        _apps.Clear();

        foreach (var app in apps)
        {
            var pinned = app;
            var icon = Create(
                pinned.Id.ToString("N"),
                Icons.TrayIcon(pinned.Path),
                pinned.Name,
                () => SafeLaunch(pinned),
                Menu("Запустить", () => SafeLaunch(pinned), "Изменить", () => _ = EditAsync(pinned), "Удалить", () => _ = DeleteAsync(pinned)));
            _apps[pinned.Id] = icon;
        }
    }

    public void Notify(string title, string message)
    {
        try
        {
            _main.ShowNotification(title, message, NotificationIcon.Error);
        }
        catch (InvalidOperationException)
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var icon in _apps.Values)
            icon.Dispose();
        _apps.Clear();
        _main.Dispose();
    }

    static TaskbarIcon Create(string name, System.Drawing.Icon icon, string tip, Action leftClick, MenuFlyout menu)
    {
        // Not added to the visual tree: Loaded would call ForceCreate again.
        var tray = new TaskbarIcon
        {
            CustomName = name,
            ToolTipText = tip,
            NoLeftClickDelay = true,
            ContextFlyout = menu,
            LeftClickCommand = new RelayCommand(leftClick),
        };
        tray.ContextMenuMode = ContextMenuMode.SecondWindow;
        tray.Icon = icon;
        tray.ForceCreate(enablesEfficiencyMode: false);
        return tray;
    }

    static MenuFlyout Menu(string a, Action aAction, string b, Action bAction, string? c = null, Action? cAction = null)
    {
        var menu = new MenuFlyout { AreOpenCloseAnimationsEnabled = false };
        menu.Items.Add(Item(a, aAction));
        menu.Items.Add(Item(b, bAction));
        if (c != null && cAction != null)
            menu.Items.Add(Item(c, cAction));
        return menu;
    }

    static MenuFlyoutItem Item(string text, Action action)
    {
        var item = new MenuFlyoutItem { Text = text };
        item.Click += (_, _) => action();
        return item;
    }

    void SafeLaunch(PinnedApp app)
    {
        try
        {
            Launch.Start(app.Path, app.Arguments, app.WorkingDirectory, app.RunAsAdmin);
        }
        catch (Exception ex)
        {
            Notify(app.Name, ex.Message);
        }
    }

    async Task EditAsync(PinnedApp app)
    {
        if (App.Window == null)
            return;
        await App.Window.EditAsync(app);
    }

    async Task DeleteAsync(PinnedApp app)
    {
        if (App.Window == null)
            return;
        await App.Window.DeleteAsync(app);
    }

    sealed class RelayCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
