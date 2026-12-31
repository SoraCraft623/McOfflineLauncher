namespace McOfflineLauncher.Services;

/// <summary>
/// Tracks consecutive rapid clicks to trigger an Easter egg (default: 5 clicks, each within 1.5s).
/// </summary>
public sealed class EasterEggClickTracker
{
    public const int DefaultRequiredClicks = 5;
    public static readonly TimeSpan DefaultMaxInterval = TimeSpan.FromMilliseconds(1500);

    private readonly int _requiredClicks;
    private readonly TimeSpan _maxInterval;
    private int _clickCount;
    private DateTimeOffset? _lastClickUtc;

    public EasterEggClickTracker(int requiredClicks = DefaultRequiredClicks, TimeSpan? maxInterval = null)
    {
        _requiredClicks = Math.Max(1, requiredClicks);
        _maxInterval = maxInterval ?? DefaultMaxInterval;
    }

    public int CurrentCount => _clickCount;

    /// <summary>
    /// Records a click at <paramref name="timestampUtc"/>.
    /// If the gap since the previous click exceeds <see cref="_maxInterval"/>, resets the count to 1.
    /// Returns true when the required consecutive click count is reached (and resets the counter).
    /// </summary>
    public bool RegisterClick(DateTimeOffset? timestampUtc = null)
    {
        var now = timestampUtc ?? DateTimeOffset.UtcNow;

        if (_lastClickUtc.HasValue && (now - _lastClickUtc.Value) > _maxInterval)
        {
            _clickCount = 0;
        }

        _clickCount++;
        _lastClickUtc = now;

        if (_clickCount >= _requiredClicks)
        {
            Reset();
            return true;
        }

        return false;
    }

    public void Reset()
    {
        _clickCount = 0;
        _lastClickUtc = null;
    }
}
