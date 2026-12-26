using Microsoft.Win32;

namespace McCentral.Core;

public static class Startup
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue("McCentral") is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue("McCentral", $"\"{Environment.ProcessPath}\" --startup");
            else key.DeleteValue("McCentral", false);
        }
    }
}
