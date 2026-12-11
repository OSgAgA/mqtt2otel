using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace mqtt2otel.Helper
{
    public static class DateTimeHelper
    {
        /// <summary>
        /// A list of identifiers used to identify a timestamp inside a message.
        /// </summary>
        private static List<string> timestampIdentifiers = new List<string>() { "timestamp", "ts", "time" };

        /// <summary>
        /// Tries to parse a string as a date and time with utc as the given default timezone. If no explicit time offset is provided the time 
        /// is interpreted as utc, otherwise the explict setting is respected. If an integer is provided it is treated as the number of 
        /// nanoseconds since the unix epoch (01.01.1970).
        /// 
        /// Result is always converted to UTC. If parsing was not successful null is returned.
        /// </summary>
        /// <example>
        ///   * "2026-11-08T12:34:56" → treated as UTC (no offset present) → 2026-11-08T12:34:56Z.
        ///   * "2026-11-08T12:34:56+02:00" → offset respected → converted to 2026-11-08T10:34:56Z.
        ///   * "2026-11-08T12:34:56Z" → respected as UTC.
        /// </example>
        /// <param name="input">The input string that should be parsed to a date time.</param>
        /// <returns></returns>
        public static bool TryParseToUtc(string input, out DateTime result)
        {
            if (DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
            {
                result = dto.UtcDateTime;
                return true;
            }

            if (long.TryParse(input, out var nanoseconds))
            {
                // calculate date time from nanoseconds till unix epoch.
                long ticksFromEpoch = nanoseconds / 100; // Convert nanoseconds to ticks (100ns units)
                long epochTicks = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks; // unix epoch

                long totalTicks = epochTicks + ticksFromEpoch;

                if (totalTicks >= DateTime.MinValue.Ticks && totalTicks <= DateTime.MaxValue.Ticks)
                {
                    result = new DateTime(totalTicks, DateTimeKind.Utc);
                    return true;
                }
            }

            result = default;
            return false;
        }

        /// <summary>
        /// Tests whether the given key represents a timestamp.
        /// </summary>
        /// <param name="key">The key under test.</param>
        /// <returns>A value indicating, whether the provided key represents a timestamp,.</returns>
        public static bool IsTimestampName(string? key)
        {
            if (key == null) return false;

            if (timestampIdentifiers.Contains(key.ToLower())) return true;

            return false;
        }

        /// <summary>
        /// Converts a DateTimeOffset to a unix timestamp.
        /// </summary>
        /// <param name="t">The date time offset to be converted.</param>
        /// <returns>The time as nanoseconds from the unix epoch.</returns>
        public static ulong ToUnixNano(DateTimeOffset t) => (ulong)(t.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks) * 100;

        /// <summary>
        /// Converts a unix timestamp to a DateTimeOffset.
        /// </summary>
        /// <param name="unixNano">The unix timestamp.</param>
        /// <returns>The converted DateTimeOffset.</returns>
        public static DateTimeOffset UnixNanoToDateTimeOffset(ulong unixNano) => DateTimeOffset.UnixEpoch.AddTicks((long)(unixNano / 100));
    }
}
