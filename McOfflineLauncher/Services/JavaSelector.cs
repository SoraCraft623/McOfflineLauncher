using System.Runtime.InteropServices;
using McOfflineLauncher.Models;

namespace McOfflineLauncher.Services;

public enum JavaCompatibilityStatus
{
    /// <summary>An exact or compatible >= required 64-bit Java is available; no install needed.</summary>
    Compatible,
    /// <summary>Only a significantly newer Java is available (e.g. Java 21 for MC needing Java 8); ask user whether to install.</summary>
    GapTooLarge,
    /// <summary>No usable Java >= required version is installed; offer one-click install.</summary>
    MissingOrTooLow
}

public sealed record JavaCompatibilityAssessment(
    JavaCompatibilityStatus Status,
    int RequiredMajor,
    int RecommendedLtsMajor,
    JavaInfo? BestAvailableJava);

public static class JavaSelector
{
    public static readonly int[] SupportedLtsMajors = [8, 11, 17, 21, 25];

    /// <summary>
    /// Maps a required Java major version to the nearest suitable LTS target in { 8, 11, 17, 21, 25 }.
    /// </summary>
    public static int GetRecommendedLtsMajor(int requiredMajorVersion) => requiredMajorVersion switch
    {
        <= 8 => 8,
        <= 11 => 11,
        <= 17 => 17,
        <= 21 => 21,
        _ => 25
    };

    /// <summary>
    /// Returns true if <paramref name="installedMajor"/> can compatibly run a version requiring
    /// <paramref name="requiredMajor"/> without a risky major-version gap.
    /// - Exact match (or matching target LTS) is always compatible.
    /// - For required >= 11: installed >= required with gap &lt;= 4 (e.g. 21 for 17, 25 for 21) is compatible.
    /// - For required &lt;= 8: Java 9+ has breaking classloader/module changes, so only Java 8 is directly compatible.
    /// </summary>
    public static bool IsVersionDirectlyCompatible(int installedMajor, int requiredMajor)
    {
        int req = requiredMajor > 0 ? requiredMajor : 8;
        if (installedMajor <= 0)
        {
            return false;
        }

        if (installedMajor == req || installedMajor == GetRecommendedLtsMajor(req))
        {
            return true;
        }

        if (req <= 8)
        {
            return false;
        }

        return installedMajor >= req && (installedMajor - req) <= 4;
    }

    public static JavaCompatibilityAssessment EvaluateCompatibility(
        IReadOnlyList<JavaInfo> availableJavas,
        int requiredMajorVersion,
        bool? isArm64Os = null)
    {
        int req = requiredMajorVersion > 0 ? requiredMajorVersion : 8;
        int targetLts = GetRecommendedLtsMajor(req);
        bool arm64Host = isArm64Os ?? (RuntimeInformation.OSArchitecture == Architecture.Arm64);

        var usable = availableJavas
            .Where(j => arm64Host ? (j.Is64Bit || j.IsArm64) : (j.Is64Bit && !j.IsArm64))
            .ToList();

        var best = SelectBest(availableJavas, req, arm64Host);

        if (usable.Count == 0)
        {
            return new JavaCompatibilityAssessment(JavaCompatibilityStatus.MissingOrTooLow, req, targetLts, best);
        }

        // 1. Any usable Java that is directly compatible (>= required and small/no gap) -> no install needed
        if (usable.Any(j => IsVersionDirectlyCompatible(j.MajorVersion, req)))
        {
            return new JavaCompatibilityAssessment(JavaCompatibilityStatus.Compatible, req, targetLts, best);
        }

        // 2. Any usable Java > required (but gap too large, e.g. Java 21 for MC needing Java 8, or Java 25 for Java 17)
        if (usable.Any(j => j.MajorVersion > req))
        {
            return new JavaCompatibilityAssessment(JavaCompatibilityStatus.GapTooLarge, req, targetLts, best);
        }

        // 3. Only older Java versions exist (< required)
        return new JavaCompatibilityAssessment(JavaCompatibilityStatus.MissingOrTooLow, req, targetLts, best);
    }

    /// <summary>
    /// Selects the best matching Java runtime for the target Minecraft version's required Java major version.
    /// On Windows ARM64, prefers native ARM64 Java first, then compatible x64 Java (via Windows x64 emulation).
    /// On Windows x64, prefers 64-bit x64 Java and ignores incompatible ARM64 Java.
    /// </summary>
    public static JavaInfo? SelectBest(
        IReadOnlyList<JavaInfo> availableJavas,
        int requiredMajorVersion,
        bool? isArm64Os = null)
    {
        if (availableJavas.Count == 0)
        {
            return null;
        }

        int targetMajor = requiredMajorVersion > 0 ? requiredMajorVersion : 8;
        bool arm64Host = isArm64Os ?? (RuntimeInformation.OSArchitecture == Architecture.Arm64);

        static int PathRank(JavaInfo j)
        {
            string p = j.JavaExePath ?? string.Empty;
            // Prefer primary JDK bin\java.exe over nested jre\bin\java.exe
            return p.Contains(@"\jre\bin\", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        int ArchRank(JavaInfo j)
        {
            if (arm64Host)
            {
                // Prefer native ARM64 on Windows ARM64, then x64 emulation
                return j.IsArm64 ? 0 : 1;
            }
            return 0;
        }

        var usable64 = availableJavas
            .Where(j => arm64Host ? (j.Is64Bit || j.IsArm64) : (j.Is64Bit && !j.IsArm64))
            .ToList();

        if (usable64.Count > 0)
        {
            // 1. Exact major match
            var exact = usable64
                .Where(j => j.MajorVersion == targetMajor)
                .OrderBy(ArchRank)
                .ThenBy(PathRank)
                .ThenByDescending(j => j.VersionString, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (exact is not null)
            {
                return exact;
            }

            // 2. Closest higher major version
            var closestHigher = usable64
                .Where(j => j.MajorVersion > targetMajor)
                .OrderBy(j => j.MajorVersion)
                .ThenBy(ArchRank)
                .ThenBy(PathRank)
                .ThenByDescending(j => j.VersionString, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (closestHigher is not null)
            {
                return closestHigher;
            }

            // 3. Highest available 64-bit Java
            return usable64
                .OrderByDescending(j => j.MajorVersion)
                .ThenBy(ArchRank)
                .ThenBy(PathRank)
                .ThenByDescending(j => j.VersionString, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        // 4. Fallback when no matching 64-bit Java is present
        return availableJavas
            .OrderByDescending(j => j.MajorVersion == targetMajor)
            .ThenByDescending(j => j.MajorVersion)
            .ThenBy(PathRank)
            .First();
    }
}
