namespace McOfflineLauncher.Services;

/// <summary>
/// Controls seasonal UI Easter eggs (e.g. Christmas livery automatically active Dec 24 – Dec 31 every year).
/// </summary>
public static class SeasonalThemeHelper
{
    public static bool IsChristmasSeason(DateTime localDate) =>
        localDate.Month == 12 && localDate.Day >= 24 && localDate.Day <= 31;

    public static bool IsChristmasSeasonNow() =>
        IsChristmasSeason(DateTime.Now);
}
