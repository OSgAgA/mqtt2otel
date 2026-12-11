using mqtt2otel.Manifest;

namespace mqtt2otel.OtelProvider
{
    public interface IOtelExporter : IAsyncDisposable
    {
        /// <summary>
        /// Gets or sets the resources, that are associated with the exporter.
        /// </summary>
        List<OtelResourceBuffer> Resources { get; set; }

        /// <summary>
        /// Gets or sets the connection associated with the exporter.
        /// </summary>
        public OtelServerConnection Connection { get; set; }

        /// <summary>
        /// Flushes all data to the otel client.
        /// </summary>
        Task FlushAsync();

        /// <summary>
        /// Called when a metric, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the metric.</param>
        /// <param name="metric">The metric that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        Task ResourceMetricWasUpdated(OtelResourceBuffer resource, OtelMetricBuffer metric, DataPointAddedEventArgs args);
    }
}