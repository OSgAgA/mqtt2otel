using mqtt2otel.OtelProvider;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using static OpenTelemetry.Proto.Trace.V1.Span.Types;

namespace mqtt2otel.Metadata
{
    public class SpanLinkTestData
    {
        /// <summary>
        /// Gets the span id of the link target.
        /// </summary>
        public string SpanId { get; set; } = string.Empty;

        /// <summary>
        /// Gets the trace id of the link target.
        /// </summary>
        public string TraceId { get; set; } = string.Empty;

        /// <summary>
        /// Gets the tags associated with the link.
        /// </summary>
        public IEnumerable<KeyValuePair<string, object?>>? Tags { get; set; } = new List<KeyValuePair<string, object?>>();

        /// <summary>
        /// Initializes a new instance of the <see cref="SpanLinkTestData"/> class.
        /// 
        /// This constructor is for serialization only and should not be called directly.
        /// </summary>
        public SpanLinkTestData() { }

        /// <summary>
        /// Initializes a new instance of the <see cref="SpanLinkTestData"/> class.
        /// </summary>
        public SpanLinkTestData(Link link)
        {
            this.SpanId = ActivitySpanId.CreateFromBytes(link.SpanId.Span).ToHexString();
            this.TraceId = ActivityTraceId.CreateFromBytes(link.TraceId.Span).ToHexString();
            this.Tags = AttributeProtoHelper.ToKeyValuePairs(link.Attributes);
        }
    }
}
