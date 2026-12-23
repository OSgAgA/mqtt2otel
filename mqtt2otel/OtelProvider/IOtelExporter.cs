using mqtt2otel.Manifest;

namespace mqtt2otel.OtelProvider
{
    public interface IOtelExporter : IAsyncDisposable
    {
        /// <summary>
        /// Gets or sets the resources, that are associated with the exporter.
        /// </summary>
        public List<OtelResourceBuffer> Resources { get; }

        /// <summary>
        /// Gets or sets the connection associated with the exporter.
        /// </summary>
        public OtelServerConnection Connection { get; }

        /// <summary>
        /// Flushes all data to the otel client.
        /// </summary>
        public Task FlushAsync();

        /// <summary>
        /// Called when a metric, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the metric.</param>
        /// <param name="metric">The metric that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public Task ResourceMetricWasUpdated(OtelResourceBuffer resource, OtelMetricBuffer metric, DataPointAddedEventArgs args);

        /// <summary>
        /// Called when a trace, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the trace.</param>
        /// <param name="trace">The trace that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public Task ResourceTraceWasUpdated(OtelResourceBuffer resource, OtelTraceBuffer trace, SpanAddedEventArgs args);

        /// <summary>
        /// Called when a log entry, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the log entry.</param>
        /// <param name="logEntry">The log entry that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public Task ResourceLogWasUpdated(OtelResourceBuffer resource, OtelLogBuffer logEntry, LogAddedEventArgs args);
    }
}