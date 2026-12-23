using Microsoft.Extensions.Logging;
using mqtt2otel.Helper;
using mqtt2otel.OtelProvider;
using mqtt2otel.Shated;
using OpenTelemetry.Logs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using YamlDotNet.Serialization;
using static Grpc.Core.Metadata;

namespace mqtt2otel.Metadata
{
    /// <summary>
    /// Represents a test outcome for log data.
    /// </summary>
    public class LogTestData
    {
        /// <summary>
        /// Gets or sets the expected timestamp.
        /// </summary>
        public DateTime Timestamp { get; set; } = DateTime.Now;

        /// <summary>
        /// Gets or sets the expected log level.
        /// </summary>
        public LogLevel LogLevel { get; set; } = LogLevel.Information;

        /// <summary>
        /// Gets or sets the expected body.
        /// </summary>
        public string? Body { get; set; } = null;

        /// <summary>
        /// Gets or sets the expected category name.
        /// </summary>
        public string? CategoryName { get; set; } = null;

        /// <summary>
        /// Gets or sets the expected attributes.
        /// </summary>
        public Dictionary<string, object?> Attributes { get; set; } = new();

        /// <summary>
        /// Gets or sets the expected span id.
        /// </summary>
        public string SpanId { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets th expected trace id.
        /// </summary>
        public string TraceId { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected TraceState.
        /// </summary>
        public string? TraceState { get; set; } = null;

        /// <summary>
        /// Gets or sets the connection information.
        /// </summary>
        public OtelServerConnectionInfo Connection { get; set; } = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="LogTestData"/> class.
        /// 
        /// This constructor is for serialization only and should not be used directly.
        /// </summary>
        public LogTestData() { }

        public static List<LogTestData> FromExporters(List<IOtelExporter> exporters)
        {
            var result = new List<LogTestData>();

            foreach (var exporter in exporters)
            {
                foreach (var resource in exporter.Resources)
                {
                    foreach (var protoRecord in resource.Logging.Records)
                    {
                        var newLogEntry = new LogTestData();

                        newLogEntry.Timestamp = DateTimeHelper.UnixNanoToDateTimeOffset(protoRecord.TimeUnixNano).UtcDateTime;
                        newLogEntry.LogLevel = TypeHelper.SeverityNumberToLogLevel(protoRecord.SeverityNumber);
                        newLogEntry.Body = protoRecord.Body.StringValue;
                        newLogEntry.CategoryName = protoRecord.EventName;

                        if (protoRecord.Attributes != null)
                        {
                            newLogEntry.Attributes = AttributeProtoHelper.ToKeyValuePairs(protoRecord.Attributes).ToDictionary();
                        }

                        if (protoRecord.TraceId.Length > 0) newLogEntry.TraceId = ActivityTraceId.CreateFromBytes(protoRecord.TraceId.Span).ToHexString();
                        if (protoRecord.SpanId.Length > 0) newLogEntry.SpanId = ActivitySpanId.CreateFromBytes(protoRecord.SpanId.Span).ToHexString();

                        result.Add(newLogEntry);
                    }
                }
            }

            return result;
        }

        /// <inheritdoc/>
        public override string ToString()
        {
            var sb = new StringBuilder();

            sb.Append("Timestamp: ");
            sb.AppendLine(this.Timestamp.ToString());

            sb.Append("  Level: ");
            sb.AppendLine(this.LogLevel.ToString());

            sb.Append("  Body: ");
            sb.AppendLine(this.Body);

            sb.Append("  Category name: ");
            sb.AppendLine(this.CategoryName);

            if (this.Attributes.Count > 0)
            {
                sb.AppendLine("  Attributes: ");
                foreach (var attribute in this.Attributes)
                {
                    sb.AppendLine($"    {attribute.Key}: {attribute.Value}");
                }
            }

            sb.Append("  Span id: ");
            sb.AppendLine(this.SpanId.ToString());

            sb.Append("  Trace id: ");
            sb.AppendLine(this.TraceId.ToString());

            sb.Append("  Trace state: ");
            sb.AppendLine(this.TraceState);

            return sb.ToString();
        }
    }
}
