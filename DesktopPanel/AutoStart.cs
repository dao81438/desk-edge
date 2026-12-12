using System;
using System.IO;
using System.Security;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace DesktopPanel;

[SupportedOSPlatform("windows")]
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "DesktopPanel";

    internal readonly record struct State(bool Enabled, bool MatchesCurrentPath, bool Available);

    private static string? Command
    {
        get
        {
            string? path = Environment.ProcessPath;
            return path is not null && File.Exists(path) &&
                !Path.GetFileName(path).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
                ? $"\"{path}\"" : null;
        }
    }

    public static State Read()
    {
        string? command = Command;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            if (key?.GetValue(EntryName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string current)
                return new State(true, string.Equals(current, command, StringComparison.OrdinalIgnoreCase), command is not null);
            return new State(false, false, command is not null);
        }
        catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException)
        {
            return new State(false, false, false);
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                key?.DeleteValue(EntryName, throwOnMissingValue: false);
                return true;
            }

            if (Command is not { } command)
                return false;
            using var startup = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (startup is null)
                return false;
            startup.SetValue(EntryName, command, RegistryValueKind.String);
            return true;
        }
        catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
