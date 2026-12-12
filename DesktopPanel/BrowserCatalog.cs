using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace DesktopPanel;

internal sealed record BrowserChoice(string Name, string? Path);

internal static class BrowserCatalog
{
    private const string Clients = @"SOFTWARE\Clients\StartMenuInternet";

    public static bool IsExecutable(string path) =>
        Path.IsPathFullyQualified(path) && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
        File.Exists(path);

    public static IEnumerable<BrowserChoice> Installed()
    {
        var found = new Dictionary<string, BrowserChoice>(StringComparer.OrdinalIgnoreCase);
        Read(Registry.CurrentUser, found);
        Read(Registry.LocalMachine, found);
        if (Environment.Is64BitOperatingSystem)
        {
            using var registry = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
            Read(registry, found);
        }
        return found.Values.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    private static void Read(RegistryKey hive, Dictionary<string, BrowserChoice> found)
    {
        try
        {
            using var clients = hive.OpenSubKey(Clients);
            if (clients is null)
                return;
            foreach (string key in clients.GetSubKeyNames())
            {
                using var app = clients.OpenSubKey(key);
                using var entry = app?.OpenSubKey(@"shell\open\command");
                if (entry?.GetValue("") is not string command)
                    continue;
                string? path = ProgramPath(command);
                if (path is null || !IsExecutable(path))
                    continue;
                string name = app?.GetValue("") as string ?? Path.GetFileNameWithoutExtension(path);
                found.TryAdd(path, new BrowserChoice(name, path));
            }
        }
        catch (Exception error) when (error is IOException or SecurityException or UnauthorizedAccessException) { }
    }

    private static string? ProgramPath(string command)
    {
        string input = Environment.ExpandEnvironmentVariables(command.Trim());
        if (input.StartsWith('"'))
        {
            int quote = input.IndexOf('"', 1);
            return quote > 1 ? input[1..quote] : null;
        }
        for (int i = 0; i < input.Length; i++)
        {
            if (i > 0 && !char.IsWhiteSpace(input[i]))
                continue;
            string candidate = input[..i].TrimEnd();
            if (IsExecutable(candidate))
                return candidate;
        }
        return IsExecutable(input) ? input : null;
    }
}
