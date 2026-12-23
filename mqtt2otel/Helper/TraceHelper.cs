using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace mqtt2otel.Helper
{
    public static class TraceHelper
    {
        /// <summary>
        /// Tries to convert an <see cref="ActivityTraceId"/> to its 16-byte representation.
        /// </summary>
        /// <param name="traceId">The trace ID to convert.</param>
        /// <param name="bytes">The bytes when successful; otherwise an empty array.</param>
        /// <returns><see langword="true"/> if the trace ID is valid (not default); otherwise <see langword="false"/>.</returns>
        public static bool TryTraceIdToBytes(ActivityTraceId traceId, out byte[] bytes)
        {
            bytes = Array.Empty<byte>();

            // default(ActivityTraceId) is the invalid all-zero ID (e.g. no current Activity).
            if (traceId == default)
            {
                return false;
            }

            int TraceIdByteLength = 16;
            byte[] buffer = new byte[TraceIdByteLength];
            traceId.CopyTo(buffer);

            bytes = buffer;
            return true;
        }

        /// <summary>
        /// Tries to convert an <see cref="ActivitySpanId"/> to its 8-byte representation.
        /// </summary>
        /// <param name="spanId">The span ID to convert.</param>
        /// <param name="bytes">The bytes when successful; otherwise an empty array.</param>
        /// <returns><see langword="true"/> if the span ID is valid (not default); otherwise <see langword="false"/>.</returns>
        public static bool TrySpanIdToBytes(ActivitySpanId spanId, out byte[] bytes)
        {
            bytes = Array.Empty<byte>();

            // default(ActivitySpanId) is the invalid all-zero ID (e.g. Activity.Current is null).
            if (spanId == default)
            {
                return false;
            }

            int SpanIdByteLength = 8;
            byte[] buffer = new byte[SpanIdByteLength];
            spanId.CopyTo(buffer);

            bytes = buffer;
            return true;
        }
    }
}
