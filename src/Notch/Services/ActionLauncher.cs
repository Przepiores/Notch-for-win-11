using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Notch.Services;

/// <summary>Uruchamia cel przycisku: skrypt .ps1/.bat/.cmd, folder albo stronę WWW.</summary>
public static class ActionLauncher
{
    /// <returns>null, gdy się udało; w przeciwnym razie komunikat po polsku.</returns>
    public static string? Launch(string? rawTarget)
    {
        if (string.IsNullOrWhiteSpace(rawTarget))
            return "Ten przycisk nie ma ustawionego celu (pole \"cel\" w config.json).";

        string target = Environment.ExpandEnvironmentVariables(rawTarget.Trim().Trim('"'));

        try
        {
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                return null;
            }

            if (Directory.Exists(target))
            {
                Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { target }, UseShellExecute = false });
                return null;
            }

            if (!File.Exists(target))
                return $"Nie znaleziono pliku ani folderu:\n{target}";

            string dir = Path.GetDirectoryName(target) ?? Environment.CurrentDirectory;
            switch (Path.GetExtension(target).ToLowerInvariant())
            {
                case ".ps1":
                    Start(new ProcessStartInfo("powershell.exe")
                    {
                        ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", target },
                        WorkingDirectory = dir,
                        UseShellExecute = false,
                    });
                    return null;

                case ".bat":
                case ".cmd":
                    Start(new ProcessStartInfo("cmd.exe")
                    {
                        Arguments = $"/c \"\"{target}\"\"",
                        WorkingDirectory = dir,
                        UseShellExecute = false,
                    });
                    return null;

                default:
                    Start(new ProcessStartInfo(target) { UseShellExecute = true, WorkingDirectory = dir });
                    return null;
            }
        }
        catch (Win32Exception ex)
        {
            return $"Nie udało się uruchomić:\n{target}\n\n{ex.Message}";
        }
        catch (Exception ex)
        {
            return $"Nieoczekiwany błąd przy uruchamianiu:\n{target}\n\n{ex.Message}";
        }
    }

    private static void Start(ProcessStartInfo psi)
    {
        using var _ = Process.Start(psi);
    }
}
