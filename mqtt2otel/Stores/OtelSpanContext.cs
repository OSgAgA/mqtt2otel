using mqtt2otel.Manifest;
using OpenTelemetry.Trace;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace mqtt2otel.Stores
{
    /// <summary>
    /// Represents the open telemetry span context.
    /// </summary>
    /// <param name="created">the creation date and time.</param>
    public class OtelSpanContext(DateTime created)
    {
        /// <summary>
        /// Gets or sets the internal id of the span.
        /// </summary>
        public string Id { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the date and time when the span was sent to the otel backend.
        /// 
        /// Null indicates, that this span has not been sent yet.
        /// </summary>
        public DateTime? Sent { get; set; } = null;

        /// <summary>
        /// Gets or sets the trace id.
        /// </summary>
        public string? TraceId { get; set; } = default;

        /// <summary>
        /// Gets or sets the span id.
        /// </summary>
        public string? SpanId { get; set; } = default;

        /// <summary>
        /// Gets or sets the trace id.
        /// </summary>
        public ActivityTraceId TraceIdAsBytes
        {
            get
            {
                if (this.TraceId == null) return default;

                return ActivityTraceId.CreateFromString(this.TraceId);
            }
        }

        /// <summary>
        /// Gets or sets the span id.
        /// </summary>
        public ActivitySpanId SpanIdAsBytes
        {
            get
            {
                if (this.TraceId == null) return default;

                return ActivitySpanId.CreateFromString(this.SpanId);
            }
        }

        /// <summary>
        /// Gets or sets the timespan for how long a span will be kept alive.
        /// </summary>
        public int RetentionInSeconds { get; set; } = 3600;

        /// <summary>
        /// Gets the date and time, when this context was created.
        /// </summary>
        public DateTime Created { get; } = created;

        /// <summary>
        /// Gets a vaule indicating, whether the retention period is expired.
        /// </summary>
        public bool IsExpired(DateTime utcNow)
        {
            return utcNow > this.Created.AddSeconds(this.RetentionInSeconds);
        }

        /// <summary>
        /// Converts this object to an <see cref="ActivityContext"/>.
        /// </summary>
        /// <returns></returns>
        public ActivityContext ToActivityContext()
        {
            return new ActivityContext(ActivityTraceId.CreateFromString(this.TraceId), ActivitySpanId.CreateFromString(this.SpanId), ActivityTraceFlags.Recorded, isRemote: true);
        }
    }
}
