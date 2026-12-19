using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Launcher;

public static class StartupTask
{
    public const string Name = "EasyLauncher";
    const string LegacyName = "Launcher";

    public static bool IsEnabled() => TaskEnabled(Name) || TaskEnabled(LegacyName);

    static bool TaskEnabled(string name)
    {
        try
        {
            dynamic folder = Connect().GetFolder(@"\");
            dynamic task = folder.GetTask(name);
            return (bool)task.Enabled;
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    public static void Enable()
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Не удалось определить путь к EasyLauncher.");
        var user = WindowsIdentity.GetCurrent().Name;
        dynamic service = Connect();
        dynamic folder = service.GetFolder(@"\");
        dynamic def = service.NewTask(0);
        def.RegistrationInfo.Description = "EasyLauncher в трее";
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
        DeleteTask(LegacyName);
    }

    public static void RetargetThisExe()
    {
        if (!IsEnabled())
            return;
        Enable();
    }

    public static void Disable()
    {
        DeleteTask(Name);
        DeleteTask(LegacyName);
    }

    static void DeleteTask(string name)
    {
        try
        {
            dynamic folder = Connect().GetFolder(@"\");
            folder.DeleteTask(name, 0);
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
