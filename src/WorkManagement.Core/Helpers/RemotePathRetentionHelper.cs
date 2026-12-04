using System;
using System.Collections.Generic;
using System.Linq;
using WorkManagement.Models;

namespace WorkManagement.Helpers;

public static class RemotePathRetentionHelper
{
    public static readonly IReadOnlyDictionary<string, int> DefaultFolderRetentionByName =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["UCDtoFJN"] = 7,
            ["FJNtoUCD"] = 14
        };

    public static string NormalizePath(string? remotePath)
    {
        if (string.IsNullOrWhiteSpace(remotePath)) return "/";
        string s = remotePath.Trim().Replace('\\', '/');
        while (s.Contains("//", StringComparison.Ordinal)) s = s.Replace("//", "/");
        if (!s.StartsWith('/')) s = "/" + s;
        if (s.Length > 1) s = s.TrimEnd('/');
        return s;
    }

    public static int GetDefaultRetentionDaysForPath(string? remotePath, int fallbackRetentionDays)
    {
        int safeFallback = fallbackRetentionDays >= 0 ? fallbackRetentionDays : 1;
        string normalized = NormalizePath(remotePath);
        if (normalized == "/")
        {
            return safeFallback;
        }

        string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int i = segments.Length - 1; i >= 0; i--)
        {
            if (DefaultFolderRetentionByName.TryGetValue(segments[i], out int presetDays))
            {
                return presetDays;
            }
        }

        return safeFallback;
    }

    public static Dictionary<string, int> NormalizeRetentionMap(IDictionary<string, int>? source)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (source == null) return result;

        foreach (var kvp in source)
        {
            if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value < 0) continue;
            string normalizedKey = NormalizePath(kvp.Key);
            result[normalizedKey] = kvp.Value;
        }

        return result;
    }

    public static Dictionary<string, int> CloneRetentionMap(IDictionary<string, int>? source)
    {
        return NormalizeRetentionMap(source);
    }

    public static bool IsPathMatch(string normalizedPath, string normalizedRulePath)
    {
        if (normalizedRulePath == "/")
        {
            return true;
        }

        if (string.Equals(normalizedPath, normalizedRulePath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return normalizedPath.StartsWith(normalizedRulePath + "/", StringComparison.OrdinalIgnoreCase);
    }

    public static int ResolveRetentionDays(string? remotePath, FtpSettings settings)
    {
        if (settings == null) return 1;
        return ResolveRetentionDays(remotePath, settings.RemotePaths, settings.RemotePathRetentionDays, settings.RetentionDays);
    }

    public static int ResolveRetentionDays(
        string? remotePath,
        IDictionary<string, int>? pathRetentionRules,
        int fallbackRetentionDays)
    {
        return ResolveRetentionDays(remotePath, remotePaths: null, pathRetentionRules, fallbackRetentionDays);
    }

    public static int ResolveRetentionDays(
        string? remotePath,
        IEnumerable<string>? remotePaths,
        IDictionary<string, int>? pathRetentionRules,
        int fallbackRetentionDays)
    {
        int fallback = fallbackRetentionDays >= 0 ? fallbackRetentionDays : 1;
        if (string.IsNullOrWhiteSpace(remotePath))
        {
            return fallback;
        }

        string normalizedTarget = NormalizePath(remotePath);
        if (pathRetentionRules != null && pathRetentionRules.Count > 0)
        {
            int bestMatchLength = -1;
            int bestDays = fallback;

            foreach (var kvp in pathRetentionRules)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value < 0) continue;
                string rulePath = NormalizePath(kvp.Key);

                if (IsPathMatch(normalizedTarget, rulePath) && rulePath.Length > bestMatchLength)
                {
                    bestMatchLength = rulePath.Length;
                    bestDays = kvp.Value;
                }
            }

            if (bestMatchLength >= 0)
            {
                return bestDays;
            }
        }

        if (remotePaths != null)
        {
            string? bestRemotePath = null;
            foreach (string rawPath in remotePaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) continue;
                string normPath = NormalizePath(rawPath);
                if (IsPathMatch(normalizedTarget, normPath) &&
                    (bestRemotePath == null || normPath.Length > bestRemotePath.Length))
                {
                    bestRemotePath = normPath;
                }
            }

            if (bestRemotePath != null)
            {
                return GetDefaultRetentionDaysForPath(bestRemotePath, fallback);
            }
        }

        return fallback;
    }

    public static List<(string Path, int RetentionDays)> GetEffectiveFolderRules(
        IEnumerable<string>? remotePaths,
        IDictionary<string, int>? pathRetentionRules,
        int fallbackRetentionDays)
    {
        int safeFallback = fallbackRetentionDays >= 0 ? fallbackRetentionDays : 1;
        var normalizedRules = NormalizeRetentionMap(pathRetentionRules);
        var orderedPaths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (remotePaths != null)
        {
            foreach (string rawPath in remotePaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath)) continue;
                string norm = NormalizePath(rawPath);
                if (seen.Add(norm))
                {
                    orderedPaths.Add(norm);
                }
            }
        }

        foreach (string rulePath in normalizedRules.Keys)
        {
            if (seen.Add(rulePath))
            {
                orderedPaths.Add(rulePath);
            }
        }

        if (orderedPaths.Count == 0)
        {
            orderedPaths.Add("/");
        }

        var result = new List<(string Path, int RetentionDays)>(orderedPaths.Count);
        foreach (string path in orderedPaths)
        {
            int days = normalizedRules.TryGetValue(path, out int explicitDays)
                ? explicitDays
                : GetDefaultRetentionDaysForPath(path, safeFallback);
            result.Add((path, days));
        }

        return result;
    }

    public static string FormatPathsWithRetention(
        IEnumerable<string>? remotePaths,
        IDictionary<string, int>? pathRetentionRules,
        int fallbackRetentionDays)
    {
        var rules = GetEffectiveFolderRules(remotePaths, pathRetentionRules, fallbackRetentionDays);
        return string.Join("; ", rules.Select(r => $"{r.Path} (+{r.RetentionDays} ngày)"));
    }

    public static string FormatRetentionSummary(
        IEnumerable<string>? remotePaths,
        IDictionary<string, int>? pathRetentionRules,
        int fallbackRetentionDays)
    {
        var rules = GetEffectiveFolderRules(remotePaths, pathRetentionRules, fallbackRetentionDays);
        var distinctDays = rules.Select(r => r.RetentionDays).Distinct().OrderBy(d => d).ToList();
        if (distinctDays.Count == 1)
        {
            return $"+{distinctDays[0]} ngày";
        }

        return $"{distinctDays.First()}–{distinctDays.Last()} ngày";
    }
}
