using mqtt2otel.Manifest;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents an otel exporter used for debugging and testing. This exporter will not send
    /// any data to an otel client.
    /// </summary>
    public class DebugOtelExporter : IOtelExporter
    {
        /// <summary>
        /// Gets or sets the resources, that are associated with the exporter.
        /// </summary>
        public List<OtelResourceBuffer> Resources { get; set; } = new();

        /// <summary>
        /// Gets or sets the connection with which the exporter was setup.
        /// </summary>
        public OtelServerConnection Connection { get; set; }

        /// <summary>
        /// Gets or sets all metrics that have should have been exported by the exporter.
        /// </summary>
        public HashSet<OtelMetricBuffer> ExportedMetrics { get; set; } = new HashSet<OtelMetricBuffer>();

        /// <summary>
        /// Gets or sets all exported spans.
        /// </summary>
        public List<OtelSpan> ExportedSpans { get; set; } = new();

        /// <summary>
        /// Gets or sets all exported log entries.
        /// </summary>
        public List<OtelLogBuffer> ExportedLogs { get; set; }= new();

        /// <summary>
        /// Initilalizes a new instance of the <see cref="DebugOtelExporter"/> class.
        /// </summary>
        /// <param name="connection">The server connection.</param>
        public DebugOtelExporter(OtelServerConnection connection)
        {
            this.Connection = connection;
        }

        /// <summary>
        /// Safely disposes the exporter.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            this.ExportedMetrics.Clear();
            this.Resources.Clear();
        }

        /// <summary>
        /// Flushes all data to the otel client.
        /// </summary>
        public async Task FlushAsync()
        {
            return;
        }

        /// <summary>
        /// Called when a metric, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the metric.</param>
        /// <param name="metric">The metric that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceMetricWasUpdated(OtelResourceBuffer resource, OtelMetricBuffer metric, DataPointAddedEventArgs args)
        {
            if (!this.ExportedMetrics.Contains(metric)) this.ExportedMetrics.Add(metric);
        }

        /// <summary>
        /// Called when a trace, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the trace.</param>
        /// <param name="trace">The trace that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceTraceWasUpdated(OtelResourceBuffer resource, OtelTraceBuffer trace, SpanAddedEventArgs args)
        {
            this.ExportedSpans.Add(args.Span);
        }

        /// <summary>
        /// Called when a log entry, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the log entry.</param>
        /// <param name="logEntry">The log entry that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceLogWasUpdated(OtelResourceBuffer resource, OtelLogBuffer logEntry, LogAddedEventArgs args)
        {
        }
    }
}
