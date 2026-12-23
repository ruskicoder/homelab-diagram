using System.Reflection;

namespace HomelabDiagram.App.Services;

/// <summary>Which build this is. The version is baked in when it is built (scripts/build-site.sh: -p:InformationalVersion).</summary>
public static class BuildInfo
{
    /// <summary>"1.0.0", "0.0.0-dev" for a build without a version.</summary>
    public static string Version { get; }

    /// <summary>The commit it was built from, short ("abc1234"), when the version names it.</summary>
    public static string? Commit { get; }

    static BuildInfo()
    {
        var informational = typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        (Version, Commit) = Parse(informational);
    }

    /// <summary>"1.0.0+abc1234" → ("1.0.0", "abc1234"); a full commit hash is shortened, a leading "v" dropped.</summary>
    public static (string Version, string? Commit) Parse(string? informational)
    {
        if (string.IsNullOrWhiteSpace(informational)) return ("0.0.0-dev", null);
        var plus = informational.IndexOf('+');
        var version = (plus < 0 ? informational : informational[..plus]).TrimStart('v');
        var commit = plus < 0 ? null : informational[(plus + 1)..];
        if (commit is { Length: > 7 } && commit.All(Uri.IsHexDigit)) commit = commit[..7];
        return (version, string.IsNullOrEmpty(commit) ? null : commit);
    }
}
