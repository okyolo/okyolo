using Microsoft.Win32;

namespace DesktopIconManager.Services;

public static class StartupManager
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RegistryKey = "DHL-DesktopIcons";

    public static bool Enable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, true);
            if (key == null) return false;
            key.SetValue(RegistryKey, GetStartupPath(), RegistryValueKind.String);
            return true;
        }
        catch { return false; }
    }

    public static bool Disable()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, true);
            if (key == null) return false;
            if (key.GetValue(RegistryKey) != null)
                key.DeleteValue(RegistryKey);
            return true;
        }
        catch { return false; }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath, false);
            return key?.GetValue(RegistryKey) != null;
        }
        catch { return false; }
    }

    private static string GetStartupPath()
    {
        var exePath = Environment.ProcessPath ?? "";
        return $"\"{exePath}\"";
    }
}
