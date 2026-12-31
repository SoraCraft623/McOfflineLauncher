namespace McOfflineLauncher.Services;

public static class PlayerHistoryHelper
{
    public const int DefaultMaxCount = 5;
    public const int YggdrasilHistoryMaxCount = 10;

    /// <summary>
    /// Normalizes a recent entry list, keeping at most <paramref name="maxCount"/> unique non-empty values.
    /// </summary>
    public static List<string> Normalize(
        IEnumerable<string>? existing,
        string? currentName = null,
        int maxCount = DefaultMaxCount,
        bool ignoreCase = false)
    {
        int limit = Math.Max(1, maxCount);
        var result = new List<string>(limit);
        var seen = new HashSet<string>(ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        void TryAdd(string? raw)
        {
            if (result.Count >= limit || string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            string trimmed = raw.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        TryAdd(currentName);

        if (existing is not null)
        {
            foreach (string name in existing)
            {
                TryAdd(name);
            }
        }

        return result;
    }

    /// <summary>
    /// Records <paramref name="playerName"/> as the most recent entry (index 0),
    /// deduplicates, and caps the total list size to <paramref name="maxCount"/> (including the current value).
    /// </summary>
    public static List<string> Record(
        IEnumerable<string>? existing,
        string? playerName,
        int maxCount = DefaultMaxCount,
        bool ignoreCase = false)
    {
        return Normalize(existing, playerName, maxCount, ignoreCase);
    }
}
