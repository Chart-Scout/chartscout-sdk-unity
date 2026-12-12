using System;
using System.Globalization;

namespace ChartScoutSdk
{
    /// <summary>UTC day, ISO week and month keys, and the protocol's time format.</summary>
    internal static class Days
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>"2026-12-11"</summary>
        public static string Day(DateTime utc) { return utc.ToString("yyyy-MM-dd", Inv); }

        /// <summary>"2026-12"</summary>
        public static string Month(DateTime utc) { return utc.ToString("yyyy-MM", Inv); }

        /// <summary>ISO week, weeks start on Monday: "2026-W50". Early January can belong to the year before.</summary>
        public static string Week(DateTime utc)
        {
            int dayOfWeek = ((int)utc.DayOfWeek + 6) % 7; // Monday = 0
            DateTime thursday = utc.Date.AddDays(3 - dayOfWeek);
            int week = (thursday.DayOfYear - 1) / 7 + 1;
            return thursday.Year.ToString("0000", Inv) + "-W" + week.ToString("00", Inv);
        }

        /// <summary>"2026-12-11T14:03:22Z"</summary>
        public static string Timestamp(DateTime utc) { return utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Inv); }

        public static bool TryParseDay(string day, out DateTime value)
        {
            return DateTime.TryParseExact(day, "yyyy-MM-dd", Inv,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);
        }

        public static bool TryParseTimestamp(string text, out DateTime value)
        {
            return DateTime.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", Inv,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);
        }

        /// <summary>Whole UTC days from one day to another, never below 0.</summary>
        public static int Between(string fromDay, string toDay)
        {
            DateTime from, to;
            if (!TryParseDay(fromDay, out from) || !TryParseDay(toDay, out to)) return 0;
            int days = (int)Math.Round((to - from).TotalDays);
            return days < 0 ? 0 : days;
        }
    }
}
