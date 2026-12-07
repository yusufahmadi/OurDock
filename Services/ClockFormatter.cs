using System.Globalization;
using OurDock.Models;

namespace OurDock.Services;

public static class ClockFormatter
{
    private const string DefaultFormat = "ddd, MMM d  HH:mm";

    public static string Format(DateTime now, TopBarClockFormat format, string? customFormat = null)
    {
        string pattern = format switch
        {
            TopBarClockFormat.DateAnd24H => "ddd, MMM d  HH:mm",
            TopBarClockFormat.DateAnd24HSeconds => "ddd, MMM d  HH:mm:ss",
            TopBarClockFormat.DateAnd12H => "ddd, MMM d  h:mm tt",
            TopBarClockFormat.TimeOnly24H => "HH:mm",
            TopBarClockFormat.TimeOnly24HSeconds => "HH:mm:ss",
            TopBarClockFormat.FullDateAndTime => "dddd, dd MMM yyyy  HH:mm",
            TopBarClockFormat.Custom => string.IsNullOrWhiteSpace(customFormat) ? DefaultFormat : customFormat.Trim(),
            _ => DefaultFormat
        };

        try
        {
            return now.ToString(pattern, CultureInfo.InvariantCulture);
        }
        catch
        {
            return now.ToString(DefaultFormat, CultureInfo.InvariantCulture);
        }
    }
}
