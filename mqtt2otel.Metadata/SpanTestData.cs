using mqtt2otel.Helper;
using mqtt2otel.OtelProvider;
using mqtt2otel.Shated;
using OpenTelemetry.Metrics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Quic;
using System.Text;

namespace mqtt2otel.Metadata
{
    public class SpanTestData
    {
        /// <summary>
        /// Gets or sets the server connection.
        /// </summary>
        public OtelServerConnectionInfo Connection { get; set; } = new();

        /// <summary>
        /// Gets the start time of the span in utc.
        /// </summary>
        public DateTime StartUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets the tags associated with the span.
        /// </summary>
        public List<OtelAttribute> Attributes { get; set; } = new List<OtelAttribute>();

        /// <summary>
        /// Gets the span duration.
        /// </summary>
        public DateTime EndUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets the trace id of the span.
        /// </summary>
        public string TraceId { get; set; } = string.Empty;

        /// <summary>
        /// Gets the span id.
        /// </summary>
        public string SpanId { get; set; } = string.Empty;

        /// <summary>
        /// Gets the span id of the parent.
        /// </summary>
        public string? ParentSpanId { get; set; } = null;

        /// <summary>
        /// Gets the span name.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets the span kind.
        /// </summary>
        public string Kind { get; set; } = string.Empty;

        /// <summary>
        /// Gets the span status.
        /// </summary>
        public string Status { get; set; } = string.Empty;

        /// <summary>
        /// Gets the events associated with the span.
        /// </summary>
        public List<SpanEventTestData> Events { get; set; } = new();

        /// <summary>
        /// Gets the links associated with the span.
        /// </summary>
        public List<SpanLinkTestData> Links { get; set; } = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="SpanTestData"/> class.
        /// 
        /// This constructor is for serialization only and should not be called directly.
        /// </summary>
        public SpanTestData() { }

        /// <summary>
        /// Creates a new list of <see cref="MetricTestData"/> from <see cref="IOtelExporter"/>s.
        /// </summary>
        /// <param name="exporters">The exporters containing the expected result.</param>
        public static List<SpanTestData> FromExporters(List<IOtelExporter> exporters)
        {
            var result = new List<SpanTestData>();

            foreach (var exporter in exporters)
            {
                foreach (var resource in exporter.Resources)
                {
                    foreach (var protoSpan in resource.Trace.Spans)
                    {
                        var newSpan = new SpanTestData();
                        newSpan.Connection = exporter.Connection.ToConnectionInfo();
                        newSpan.StartUtc = DateTimeHelper.UnixNanoToDateTimeOffset(protoSpan.StartTimeUnixNano).UtcDateTime;
                        newSpan.Attributes = AttributeProtoHelper.ToOtelAttributes(protoSpan.Attributes);
                        newSpan.EndUtc = DateTimeHelper.UnixNanoToDateTimeOffset(protoSpan.EndTimeUnixNano).UtcDateTime;
                        newSpan.TraceId = ActivityTraceId.CreateFromBytes(protoSpan.TraceId.Span).ToHexString();
                        newSpan.SpanId = ActivitySpanId.CreateFromBytes(protoSpan.SpanId.Span).ToHexString();
                        if (protoSpan.ParentSpanId.Length > 0) newSpan.ParentSpanId = ActivitySpanId.CreateFromBytes(protoSpan.ParentSpanId.Span).ToHexString();
                        newSpan.Name = protoSpan.Name;
                        newSpan.Kind = protoSpan.Kind.ToString();
                        newSpan.Status = protoSpan.Status.Code.ToString();

                        foreach (var evt in protoSpan.Events)
                        {
                            newSpan.Events.Add(new SpanEventTestData(evt));
                        }

                        foreach (var link in protoSpan.Links)
                        {
                            newSpan.Links.Add(new SpanLinkTestData(link));
                        }

                        result.Add(newSpan);
                    }
                }
            }

            return result;
        }
    }
}
