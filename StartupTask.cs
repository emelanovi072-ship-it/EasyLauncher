using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Launcher;

public static class StartupTask
{
    public const string Name = "Launcher";

    public static bool IsEnabled()
    {
        try
        {
            dynamic folder = Connect().GetFolder(@"\");
            dynamic task = folder.GetTask(Name);
            return (bool)task.Enabled;
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    public static void Enable()
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Не удалось определить путь к лаунчеру.");
        var user = WindowsIdentity.GetCurrent().Name;
        dynamic service = Connect();
        dynamic folder = service.GetFolder(@"\");
        dynamic def = service.NewTask(0);
        def.RegistrationInfo.Description = "Лаунчер в трее";
        def.Principal.RunLevel = 1;
        def.Principal.LogonType = 3;
        def.Principal.UserId = user;
        def.Settings.Enabled = true;
        def.Settings.DisallowStartIfOnBatteries = false;
        def.Settings.StopIfGoingOnBatteries = false;
        def.Settings.AllowDemandStart = true;
        def.Settings.StartWhenAvailable = true;
        def.Settings.ExecutionTimeLimit = "PT0S";
        dynamic trigger = def.Triggers.Create(9);
        trigger.Id = "Logon";
        trigger.UserId = user;
        dynamic action = def.Actions.Create(0);
        action.Path = exe;
        action.Arguments = "--tray";
        folder.RegisterTaskDefinition(Name, def, 6, Type.Missing, Type.Missing, 3, Type.Missing);
    }

    public static void RetargetThisExe()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !IsEnabled())
            return;

        var command = "\"" + exe + "\" --tray";
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "schtasks.exe",
            Arguments = "/Change /TN \"" + Name + "\" /TR \"" + command.Replace("\"", "\\\"") + "\"",
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        process?.WaitForExit(8000);
    }

    public static void Disable()
    {
        try
        {
            dynamic folder = Connect().GetFolder(@"\");
            folder.DeleteTask(Name, 0);
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException)
        {
        }
    }

    static dynamic Connect()
    {
        var type = Type.GetTypeFromProgID("Schedule.Service")
            ?? throw new InvalidOperationException("Планировщик заданий недоступен.");
        dynamic service = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Планировщик заданий недоступен.");
        service.Connect();
        return service;
    }
}
