using System;
using System.Globalization;

namespace BetterKingdom.Collectors
{
    internal static class DayClockRules
    {
        // The runtime driver polls at 10 Hz; native readiness is checked at 4 Hz.
        // This bounds scene-state response without invoking the DayClock driver every frame.
        internal const float DriverPollIntervalSeconds = 0.1f;

        internal static bool TryFormat(int day, float currentTime, string season, int seasonDay, out string text)
        {
            text = null;
            if (day < 1 || float.IsNaN(currentTime) || float.IsInfinity(currentTime) ||
                currentTime < 0f || currentTime > 24f) return false;

            int hour = (int)Math.Truncate(currentTime);
            int minute = (int)Math.Truncate((currentTime - hour) * 60f);
            if (hour < 0 || hour > 24 || minute < 0 || minute > 59) return false;
            if (hour == 24 && minute != 0) return false;
            string seasonLabel = string.IsNullOrWhiteSpace(season) ? "Season --" : season.Trim();
            string seasonDayLabel = seasonDay > 0
                ? " · Day " + seasonDay.ToString(CultureInfo.InvariantCulture)
                : string.Empty;
            text = "Day " + day.ToString(CultureInfo.InvariantCulture) + "  " +
                hour.ToString("D2", CultureInfo.InvariantCulture) + ":" +
                minute.ToString("D2", CultureInfo.InvariantCulture) + "\n" + seasonLabel + seasonDayLabel;
            return true;
        }
    }
}
