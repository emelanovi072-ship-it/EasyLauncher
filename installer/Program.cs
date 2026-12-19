using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace EasyLauncher.Setup;

static class Program
{
    public const string AppName = "EasyLauncher";
    public const string Version = "1.0.2";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\EasyLauncher";

    public const string LicenseText =
        "Лицензионное соглашение EasyLauncher\r\n\r\n" +
        "Используя EasyLauncher, вы принимаете эти условия.\r\n\r\n" +
        "1. EasyLauncher можно устанавливать и использовать на своих компьютерах.\r\n" +
        "2. Программа хранит список ярлыков и настройку автозапуска только на этом компьютере, в папке %AppData%\\EasyLauncher.\r\n" +
        "3. EasyLauncher не отправляет эти данные в интернет и не собирает статистику.\r\n" +
        "4. Если включить автозапуск, программа создаст задание планировщика Windows для текущего пользователя.\r\n" +
        "5. При ошибке программа может записать локальный журнал в %AppData%\\EasyLauncher\\crash.log.\r\n" +
        "6. Установщик записывает файлы в выбранную папку и сведения для удаления в реестр Windows.\r\n\r\n" +
        "Чтобы установить программу, нажмите «Принимаю».";

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var uninstall = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
        Application.Run(new SetupForm(uninstall));
    }

    public static string DefaultInstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);

    public static long PayloadBytes()
    {
        using var zip = OpenPayload();
        return zip.Entries.Sum(e => e.Length);
    }

    public static void Install(string installDir, bool startMenu, bool desktop, IProgress<(string Text, int Percent)> progress)
    {
        installDir = Path.GetFullPath(installDir);
        if (Process.GetProcessesByName(AppName).Length > 0)
            throw new InvalidOperationException("Закройте EasyLauncher и запустите установку снова.");

        progress.Report(("Копирование файлов...", 0));
        Directory.CreateDirectory(installDir);
        ExtractPayload(installDir, progress);

        var setupCopy = Path.Combine(installDir, "EasyLauncher-Setup.exe");
        File.Copy(Environment.ProcessPath!, setupCopy, overwrite: true);

        progress.Report(("Создание ярлыков...", 95));
        var exe = Path.Combine(installDir, "EasyLauncher.exe");
        var startMenuPath = StartMenuShortcut();
        var desktopPath = DesktopShortcut();
        if (startMenu)
            WriteShortcut(startMenuPath, exe, installDir);
        else
            DeleteIfExists(startMenuPath);
        if (desktop)
            WriteShortcut(desktopPath, exe, installDir);
        else
            DeleteIfExists(desktopPath);

        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "EasyLauncher");
        key.SetValue("InstallLocation", installDir);
        key.SetValue("DisplayIcon", exe);
        key.SetValue("UninstallString", "\"" + setupCopy + "\" /uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        progress.Report(("Готово", 100));
    }

    public static void Uninstall()
    {
        if (Process.GetProcessesByName(AppName).Length > 0)
            throw new InvalidOperationException("Закройте EasyLauncher и запустите удаление снова.");

        var installDir = ReadInstallDir();
        DeleteIfExists(StartMenuShortcut());
        DeleteIfExists(DesktopShortcut());
        Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

        if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
            return;

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ping 127.0.0.1 -n 2 >nul & rmdir /s /q \"" + installDir + "\"",
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }

    public static Image LoadImage(string fileName)
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
        using var stream = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException("Не найден рисунок установщика.");
        using var image = Image.FromStream(stream);
        return new Bitmap(image);
    }

    static string StartMenuShortcut() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs", "EasyLauncher.lnk");

    static string DesktopShortcut() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "EasyLauncher.lnk");

    static string? ReadInstallDir()
    {
        using var key = Registry.LocalMachine.OpenSubKey(UninstallKey);
        return key?.GetValue("InstallLocation") as string;
    }

    static ZipArchive OpenPayload()
    {
        var asm = Assembly.GetExecutingAssembly();
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase));
        var stream = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException("В установщике нет файлов программы.");
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }

    static void ExtractPayload(string dest, IProgress<(string Text, int Percent)> progress)
    {
        using var zip = OpenPayload();
        var files = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
        var root = Path.GetFullPath(dest) + Path.DirectorySeparatorChar;
        for (var i = 0; i < files.Count; i++)
        {
            var entry = files[i];
            var path = Path.GetFullPath(Path.Combine(dest, entry.FullName));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Некорректный путь в архиве установщика.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
            var percent = files.Count == 0 ? 90 : (int)((i + 1) * 90.0 / files.Count);
            progress.Report(("Копирование: " + entry.Name, percent));
        }
    }

    static void WriteShortcut(string path, string exe, string workDir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Не удалось создать ярлык.");
        dynamic shell = Activator.CreateInstance(type)!;
        var shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = exe;
        shortcut.WorkingDirectory = workDir;
        shortcut.Description = AppName;
        shortcut.Save();
    }

    static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}

sealed class SetupForm : Form
{
    readonly bool _uninstall;
    readonly Panel _body = new() { Dock = DockStyle.Fill };
    readonly Panel _buttons = new() { Dock = DockStyle.Bottom, Height = 48 };
    readonly Button _back = new() { Text = "< Назад", Width = 84, Height = 26 };
    readonly Button _next = new() { Width = 96, Height = 26 };
    readonly Button _cancel = new() { Text = "Отмена", Width = 84, Height = 26 };
    readonly Image _banner = Program.LoadImage("banner.png");
    readonly Image _headerIcon = Program.LoadImage("header.png");
    int _step;
    bool _startMenu = true;
    bool _desktop = true;
    string _folder = Program.DefaultInstallDir;

    public SetupForm(bool uninstall)
    {
        _uninstall = uninstall;
        Text = uninstall ? "Удаление EasyLauncher" : "EasyLauncher " + Program.Version;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(498, 362);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);

        _buttons.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _buttons.Width, 0);
        _back.Click += (_, _) => Go(-1);
        _next.Click += async (_, _) => await NextAsync();
        _cancel.Click += (_, _) => Close();
        _buttons.Controls.Add(_back);
        _buttons.Controls.Add(_next);
        _buttons.Controls.Add(_cancel);
        Controls.Add(_body);
        Controls.Add(_buttons);
        ResizeButtons();
        ShowStep();
    }

    void ResizeButtons()
    {
        _cancel.Left = _buttons.Width - _cancel.Width - 12;
        _next.Left = _cancel.Left - _next.Width - 8;
        _back.Left = _next.Left - _back.Width - 8;
        _cancel.Top = _next.Top = _back.Top = 12;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_buttons != null)
            ResizeButtons();
    }

    void ShowStep()
    {
        _body.Controls.Clear();
        if (_uninstall)
        {
            AddInnerHeader("Удаление EasyLauncher", "Программа будет удалена с этого компьютера.");
            _body.Controls.Add(new Label
            {
                Left = 22,
                Top = 78,
                Width = 450,
                Height = 60,
                Text = "Список ярлыков в %AppData%\\EasyLauncher останется.",
            });
            _next.Text = "Удалить";
            _back.Visible = false;
            _cancel.Visible = true;
            return;
        }

        switch (_step)
        {
            case 0:
                AddWelcome("Вас приветствует мастер установки EasyLauncher",
                    "EasyLauncher держит ярлыки программ в системном трее и запускает их от администратора или от обычного пользователя.\r\n\r\nНажмите кнопку «Далее» для продолжения.");
                _next.Text = "Далее >";
                _back.Visible = false;
                break;
            case 1:
                AddInnerHeader("Лицензионное соглашение", "Перед установкой ознакомьтесь с условиями.");
                _body.Controls.Add(new Label
                {
                    Left = 22,
                    Top = 64,
                    Width = 450,
                    Height = 32,
                    Text = "Нажмите «Принимаю», чтобы продолжить установку.",
                });
                _body.Controls.Add(new TextBox
                {
                    Left = 22,
                    Top = 98,
                    Width = 454,
                    Height = 168,
                    Multiline = true,
                    ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Text = Program.LicenseText,
                });
                _next.Text = "Принимаю";
                _back.Visible = true;
                break;
            case 2:
                AddInnerHeader("Компоненты устанавливаемой программы", "Выберите компоненты, которые хотите установить.");
                AddComponent("EasyLauncher (обязательно)", true, false, 78, null);
                AddComponent("Ярлык в меню «Пуск»", _startMenu, true, 104, value => _startMenu = value);
                AddComponent("Ярлык на рабочем столе", _desktop, true, 130, value => _desktop = value);
                _body.Controls.Add(new Label
                {
                    Left = 22,
                    Top = 176,
                    Width = 220,
                    Height = 36,
                    Text = "Требуется на диске: " + FormatSize(Program.PayloadBytes()),
                });
                _next.Text = "Далее >";
                _back.Visible = true;
                break;
            case 3:
                AddInnerHeader("Выбор папки установки", "Выберите папку для установки EasyLauncher.");
                _body.Controls.Add(new Label
                {
                    Left = 22,
                    Top = 70,
                    Width = 450,
                    Height = 48,
                    Text = "Программа установит EasyLauncher в указанную папку. Чтобы выбрать другую папку, нажмите «Обзор».",
                });
                _body.Controls.Add(new Label { Left = 22, Top = 140, Width = 200, Text = "Папка установки" });
                var folder = new TextBox { Left = 22, Top = 162, Width = 340, Text = _folder };
                folder.TextChanged += (_, _) => _folder = folder.Text;
                var browse = new Button { Text = "Обзор...", Left = 370, Top = 160, Width = 100, Height = 26 };
                browse.Click += (_, _) => Browse(folder);
                _body.Controls.Add(folder);
                _body.Controls.Add(browse);
                _body.Controls.Add(new Label
                {
                    Left = 22,
                    Top = 204,
                    Width = 450,
                    Height = 40,
                    Text = DiskText(_folder),
                });
                _next.Text = "Установить";
                _back.Visible = true;
                break;
            case 4:
                AddInnerHeader("Копирование файлов", "Подождите, идет копирование файлов EasyLauncher...");
                var status = new Label { Name = "status", Left = 22, Top = 78, Width = 450, Height = 36, Text = "Подготовка..." };
                var bar = new ProgressBar { Name = "bar", Left = 22, Top = 120, Width = 454, Height = 22 };
                _body.Controls.Add(status);
                _body.Controls.Add(bar);
                _next.Visible = false;
                _back.Visible = false;
                _cancel.Enabled = false;
                break;
            default:
                AddWelcome("Завершение работы мастера установки EasyLauncher",
                    "EasyLauncher установлен. Ярлыки созданы там, где вы их отметили.\r\n\r\nНажмите «Готово», чтобы закрыть мастер.");
                _next.Text = "Готово";
                _next.Visible = true;
                _back.Visible = false;
                _cancel.Visible = false;
                break;
        }
    }

    void AddWelcome(string title, string text)
    {
        _body.Controls.Add(new PictureBox
        {
            Left = 0,
            Top = 0,
            Width = 164,
            Height = _body.Height,
            Image = _banner,
            SizeMode = PictureBoxSizeMode.StretchImage,
        });
        _body.Controls.Add(new Label
        {
            Left = 180,
            Top = 16,
            Width = 300,
            Height = 52,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            Text = title,
        });
        _body.Controls.Add(new Label
        {
            Left = 180,
            Top = 78,
            Width = 300,
            Height = 180,
            Text = text,
        });
    }

    void AddInnerHeader(string title, string subtitle)
    {
        _body.Controls.Add(new Label
        {
            Left = 22,
            Top = 12,
            Width = 400,
            Height = 22,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Text = title,
        });
        _body.Controls.Add(new Label
        {
            Left = 22,
            Top = 34,
            Width = 400,
            Height = 20,
            Text = subtitle,
        });
        _body.Controls.Add(new PictureBox
        {
            Left = 436,
            Top = 8,
            Width = 40,
            Height = 40,
            Image = _headerIcon,
            SizeMode = PictureBoxSizeMode.Zoom,
        });
        _body.Controls.Add(new Label { Left = 0, Top = 56, Width = _body.Width, Height = 2, BorderStyle = BorderStyle.Fixed3D });
    }

    void AddComponent(string text, bool isChecked, bool enabled, int top, Action<bool>? changed)
    {
        var box = new CheckBox { Left = 28, Top = top, Width = 420, Text = text, Checked = isChecked, Enabled = enabled };
        if (changed != null)
            box.CheckedChanged += (_, _) => changed(box.Checked);
        _body.Controls.Add(box);
    }

    void Browse(TextBox folder)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выберите папку установки",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(folder.Text) ? folder.Text : Program.DefaultInstallDir,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var selected = dialog.SelectedPath;
        folder.Text = string.Equals(Path.GetFileName(selected.TrimEnd(Path.DirectorySeparatorChar)), Program.AppName, StringComparison.OrdinalIgnoreCase)
            ? selected
            : Path.Combine(selected, Program.AppName);
        _folder = folder.Text;
    }

    static string DiskText(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(string.IsNullOrWhiteSpace(folder) ? Program.DefaultInstallDir : folder));
            var drive = new DriveInfo(root!);
            return "Требуется на диске: " + FormatSize(Program.PayloadBytes()) + "\r\nДоступно на диске: " + FormatSize(drive.AvailableFreeSpace);
        }
        catch (Exception)
        {
            return "Требуется на диске: " + FormatSize(Program.PayloadBytes());
        }
    }

    static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return (bytes / (1024d * 1024 * 1024)).ToString("0.0") + " Гбайт";
        return (bytes / (1024d * 1024)).ToString("0.0") + " Мбайт";
    }

    void Go(int delta)
    {
        _step += delta;
        ShowStep();
    }

    async Task NextAsync()
    {
        if (_uninstall)
        {
            await RunUninstallAsync();
            return;
        }
        if (_step >= 5)
        {
            Close();
            return;
        }
        if (_step < 3)
        {
            Go(1);
            return;
        }

        var folder = _folder.Trim();
        if (folder.Length == 0)
        {
            MessageBox.Show(this, "Укажите папку установки.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _step = 4;
        ShowStep();
        var status = _body.Controls.Find("status", false).OfType<Label>().First();
        var bar = _body.Controls.Find("bar", false).OfType<ProgressBar>().First();
        try
        {
            var progress = new Progress<(string Text, int Percent)>(item =>
            {
                status.Text = item.Text;
                bar.Value = Math.Clamp(item.Percent, 0, 100);
            });
            await Task.Run(() => Program.Install(folder, _startMenu, _desktop, progress));
            _step = 5;
            _cancel.Enabled = true;
            ShowStep();
        }
        catch (Exception ex)
        {
            _step = 3;
            _cancel.Enabled = true;
            _next.Visible = true;
            ShowStep();
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    async Task RunUninstallAsync()
    {
        _next.Enabled = false;
        try
        {
            await Task.Run(Program.Uninstall);
            MessageBox.Show(this, "EasyLauncher удалён.", Text);
            Close();
        }
        catch (Exception ex)
        {
            _next.Enabled = true;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _banner.Dispose();
        _headerIcon.Dispose();
        base.OnFormClosed(e);
    }
}
