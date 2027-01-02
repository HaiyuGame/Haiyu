using System;
using System.Collections.Generic;
using System.IO;

namespace Waves.Core.Helpers;

public static class AdbPathDiscoveryHelper
{
    private static readonly string[] KnownEmulatorPaths =
    [
        @"C:\Program Files\Netease\MuMuPlayerGlobal-12.0\shell\adb.exe",
        @"C:\Program Files\Netease\MuMu Player 12\shell\adb.exe",
        @"D:\Program Files\Netease\MuMu Player 12\shell\adb.exe",
        @"E:\MuMu Player 12\shell\adb.exe",
        @"C:\LDPlayer\LDPlayer9\adb.exe",
        @"D:\LDPlayer\LDPlayer9\adb.exe",
        @"C:\Program Files (x86)\Nox\bin\nox_adb.exe",
    ];

    public static IReadOnlyList<string> BuildCandidatePaths(
        string? pathEnv = null,
        string? localAppData = null,
        string? userProfile = null
    )
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        void AddCandidate(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            if (seen.Add(path))
                result.Add(path);
        }

        string? effectivePath = pathEnv ?? Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(effectivePath))
        {
            foreach (string rawDir in effectivePath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string dir = rawDir.Trim().Trim('"');
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    AddCandidate(Path.Combine(dir, "adb.exe"));
                }
            }
        }

        string? effectiveLocalAppData = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(effectiveLocalAppData))
        {
            AddCandidate(Path.Combine(effectiveLocalAppData, "Android", "Sdk", "platform-tools", "adb.exe"));
        }

        string? effectiveUserProfile = userProfile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(effectiveUserProfile))
        {
            AddCandidate(Path.Combine(effectiveUserProfile, "AppData", "Local", "Android", "Sdk", "platform-tools", "adb.exe"));
        }

        foreach (string known in KnownEmulatorPaths)
        {
            AddCandidate(known);
        }

        return result;
    }

    public static string? FindFirstExistingAdb(
        IEnumerable<string>? candidatePaths = null,
        Func<string, bool>? fileExists = null
    )
    {
        var candidates = candidatePaths ?? BuildCandidatePaths();
        var exists = fileExists ?? File.Exists;

        foreach (string candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
