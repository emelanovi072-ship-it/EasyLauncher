using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Launcher;

public readonly record struct LaunchCommand(string FileName, string Arguments);

public static class Launch
{
    public static LaunchCommand Build(string path, string? arguments)
    {
        var args = arguments?.Trim() ?? "";
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".exe" or ".com" => new LaunchCommand(path, args),
            ".bat" or ".cmd" => new LaunchCommand(CmdPath(), CmdScript(path, args)),
            ".ps1" => new LaunchCommand(PowerShellPath(), PsScript(path, args)),
            ".vbs" or ".js" => new LaunchCommand(WscriptPath(), Append(Quote(path), args)),
            // ponytail: user arguments are appended raw, so quotes inside them can confuse cmd /c. Upgrade path: parse and re-escape per host.
            _ => new LaunchCommand(CmdPath(), StartAssoc(path, args)),
        };
    }

    public static void Start(string path, string? arguments, string? workingDirectory, bool runAsAdmin)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.", path);

        var command = Build(path, arguments);
        var workDir = WorkDir(path, workingDirectory);
        if (runAsAdmin)
            StartElevated(command, workDir);
        else
            StartMedium(command, workDir);
    }

    public static void SelfCheck()
    {
        var exe = Build(@"C:\Tools\app.exe", "a b");
        Require(exe.FileName.Equals(@"C:\Tools\app.exe", StringComparison.OrdinalIgnoreCase) && exe.Arguments == "a b", "exe", exe);

        var bat = Build(@"C:\Tools\run.bat", "");
        Require(bat.FileName.EndsWith(@"\cmd.exe", StringComparison.OrdinalIgnoreCase)
            && bat.Arguments.Contains("/c", StringComparison.Ordinal)
            && bat.Arguments.Contains(@"C:\Tools\run.bat", StringComparison.OrdinalIgnoreCase), "bat", bat);

        var ps1 = Build(@"C:\Tools\My Scripts\run.ps1", "-x");
        Require(ps1.FileName.EndsWith(@"\powershell.exe", StringComparison.OrdinalIgnoreCase)
            && ps1.Arguments.Contains("-NoProfile", StringComparison.Ordinal)
            && ps1.Arguments.Contains("-ExecutionPolicy Bypass", StringComparison.Ordinal)
            && ps1.Arguments.Contains("-File", StringComparison.Ordinal)
            && ps1.Arguments.Contains("\"C:\\Tools\\My Scripts\\run.ps1\"", StringComparison.Ordinal)
            && ps1.Arguments.TrimEnd().EndsWith("-x", StringComparison.Ordinal), "ps1", ps1);

        var vbs = Build(@"C:\Tools\a.vbs", "");
        Require(vbs.FileName.EndsWith(@"\wscript.exe", StringComparison.OrdinalIgnoreCase)
            && vbs.Arguments.Contains(@"C:\Tools\a.vbs", StringComparison.OrdinalIgnoreCase), "vbs", vbs);

        var py = Build(@"C:\Tools\a.py", "1");
        Require(py.FileName.EndsWith(@"\cmd.exe", StringComparison.OrdinalIgnoreCase)
            && py.Arguments.Contains("start", StringComparison.Ordinal)
            && py.Arguments.Contains("\"C:\\Tools\\a.py\" 1", StringComparison.Ordinal), "py", py);
    }

    static void Require(bool ok, string name, LaunchCommand command)
    {
        if (!ok)
            throw new InvalidOperationException($"{name}: {command.FileName} {command.Arguments}");
    }

    static void StartElevated(LaunchCommand command, string? workDir)
    {
        var info = new ProcessStartInfo
        {
            FileName = command.FileName,
            Arguments = command.Arguments,
            UseShellExecute = false,
        };
        if (workDir != null)
            info.WorkingDirectory = workDir;
        using var _ = Process.Start(info);
    }

    static void StartMedium(LaunchCommand command, string? workDir)
    {
        var shell = GetShellWindow();
        if (shell == IntPtr.Zero)
            throw new InvalidOperationException("Проводник не запущен, поэтому без прав администратора запустить нельзя.");

        GetWindowThreadProcessId(shell, out var pid);
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        var token = IntPtr.Zero;
        var primary = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(process, TokenDuplicate | TokenQuery, out token))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!DuplicateTokenEx(token, MaximumAllowed, IntPtr.Zero, SecurityImpersonation, TokenPrimary, out primary))
                throw new Win32Exception(Marshal.GetLastWin32Error());

            var commandLine = new StringBuilder(Quote(command.FileName) + (command.Arguments.Length == 0 ? "" : " " + command.Arguments));
            var si = new StartupInfo { cb = Marshal.SizeOf<StartupInfo>() };
            if (!CreateProcessWithTokenW(primary, 0, command.FileName, commandLine, 0, IntPtr.Zero, workDir, ref si, out var pi))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            CloseHandle(pi.thread);
            CloseHandle(pi.process);
        }
        finally
        {
            if (primary != IntPtr.Zero)
                CloseHandle(primary);
            if (token != IntPtr.Zero)
                CloseHandle(token);
            CloseHandle(process);
        }
    }

    static string? WorkDir(string path, string? workingDirectory)
    {
        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
            return workingDirectory;
        var dir = Path.GetDirectoryName(path);
        return !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : null;
    }

    static string CmdPath() => Path.Combine(Environment.SystemDirectory, "cmd.exe");
    static string PowerShellPath() => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    static string WscriptPath() => Path.Combine(Environment.SystemDirectory, "wscript.exe");

    static string CmdScript(string path, string args) => $"/s /c \" {Quote(path)}{Tail(args)} \"";
    static string PsScript(string path, string args) => $"-NoProfile -ExecutionPolicy Bypass -File {Quote(path)}{Tail(args)}";
    static string StartAssoc(string path, string args) => $"/s /c \" start \"\" {Quote(path)}{Tail(args)} \"";
    static string Append(string quotedPath, string args) => quotedPath + Tail(args);
    static string Tail(string args) => args.Length == 0 ? "" : " " + args;
    static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

    const uint ProcessQueryLimitedInformation = 0x1000;
    const uint TokenDuplicate = 0x0002;
    const uint TokenQuery = 0x0008;
    const uint MaximumAllowed = 0x02000000;
    const int SecurityImpersonation = 2;
    const int TokenPrimary = 1;

    [DllImport("user32.dll")]
    static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool DuplicateTokenEx(IntPtr existing, uint access, IntPtr attributes, int impersonation, int type, out IntPtr primary);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessWithTokenW(
        IntPtr token,
        uint logonFlags,
        string application,
        StringBuilder commandLine,
        uint creationFlags,
        IntPtr environment,
        string? directory,
        ref StartupInfo startup,
        out ProcessInformation process);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct StartupInfo
    {
        public int cb;
        public string? reserved;
        public string? desktop;
        public string? title;
        public int x, y, xSize, ySize, xCountChars, yCountChars, fillAttribute, flags;
        public short showWindow;
        public short reserved2;
        public IntPtr reserved2Ptr;
        public IntPtr stdInput, stdOutput, stdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public IntPtr process;
        public IntPtr thread;
        public int processId;
        public int threadId;
    }
}
