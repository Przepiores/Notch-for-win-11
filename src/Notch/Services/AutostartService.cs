using System;
using Microsoft.Win32;

namespace Notch.Services;

/// <summary>Autostart przez HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
public static class AutostartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Notch";

    private static string ExePath => Environment.ProcessPath ?? throw new InvalidOperationException("Nie znam ścieżki do Notch.exe.");
    private static string Command => $"\"{ExePath}\"";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled) key.SetValue(ValueName, Command, RegistryValueKind.String);
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Jeśli autostart jest włączony, a plik .exe został przeniesiony, poprawia ścieżkę.</summary>
    public static void RepairPathIfMoved()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key?.GetValue(ValueName) is string current &&
            !string.Equals(current, Command, StringComparison.OrdinalIgnoreCase))
        {
            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }
    }
}
