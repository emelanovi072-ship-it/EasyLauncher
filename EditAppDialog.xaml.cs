using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Launcher;

public sealed partial class EditAppDialog : ContentDialog
{
    readonly Guid _id;

    public EditAppDialog(PinnedApp? existing)
    {
        InitializeComponent();
        if (existing == null)
        {
            Title = "Новое приложение";
            _id = Guid.NewGuid();
            AdminBox.IsChecked = true;
            return;
        }

        Title = "Приложение";
        _id = existing.Id;
        NameBox.Text = existing.Name;
        PathBox.Text = existing.Path;
        ArgsBox.Text = existing.Arguments;
        DirBox.Text = existing.WorkingDirectory;
        AdminBox.IsChecked = existing.RunAsAdmin;
    }

    public PinnedApp Create()
    {
        var app = new PinnedApp { Id = _id };
        Apply(app);
        return app;
    }

    public void Apply(PinnedApp target)
    {
        target.Name = NameBox.Text.Trim();
        target.Path = PathBox.Text.Trim();
        target.Arguments = ArgsBox.Text.Trim();
        target.WorkingDirectory = DirBox.Text.Trim();
        target.RunAsAdmin = AdminBox.IsChecked == true;
    }

    void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        var path = Pickers.PickFile(App.Hwnd);
        if (string.IsNullOrEmpty(path))
            return;
        PathBox.Text = path;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
            NameBox.Text = System.IO.Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(DirBox.Text))
            DirBox.Text = System.IO.Path.GetDirectoryName(path) ?? "";
    }

    void BrowseDir_Click(object sender, RoutedEventArgs e)
    {
        var path = Pickers.PickFolder(App.Hwnd);
        if (!string.IsNullOrEmpty(path))
            DirBox.Text = path;
    }

    void OnPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var path = PathBox.Text.Trim();
        if (path.Length == 0 || !File.Exists(path))
        {
            args.Cancel = true;
            ErrorText.Text = "Файл не найден.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        if (string.IsNullOrWhiteSpace(NameBox.Text))
            NameBox.Text = System.IO.Path.GetFileNameWithoutExtension(path);

        var dir = DirBox.Text.Trim();
        if (dir.Length > 0 && !Directory.Exists(dir))
        {
            args.Cancel = true;
            ErrorText.Text = "Рабочая папка не найдена.";
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        ErrorText.Visibility = Visibility.Collapsed;
    }
}
