using mqtt2otel.Shared.Helper;
using OpenTelemetry.Metrics;
using OpenTelemetry.Proto.Collector.Metrics.V1;
using OpenTelemetry.Proto.Common.V1;
using OpenTelemetry.Proto.Metrics.V1;
using OpenTelemetry.Proto.Resource.V1;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents an open telemetry resource.
    /// </summary>
    public class OtelResourceBuffer
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="OtelResourceBuffer"/> class.
        /// </summary>
        /// <param name="exporter">The otel exporter to be used.</param>
        /// <param name="serviceName">The service name of the resource.</param>
        /// <param name="serviceNamespace">The service namespace.</param>
        /// <param name="serviceVersion">The service version.</param>
        /// <param name="attributes">The attributes associated with the resource.</param>
        /// <param name="scope">The otel scope.</param>
        public OtelResourceBuffer(IOtelExporter exporter, string? serviceName, string? serviceNamespace, string? serviceVersion, List<OtelAttribute> attributes, OtelScopeBuffer scope)
        {
            if (serviceName != null) this.Resource.Attributes.Add(AttributeHelper.Attr("service.name", serviceName));
            if (serviceNamespace != null) this.Resource.Attributes.Add(AttributeHelper.Attr("service.namespace", serviceNamespace));
            if (serviceVersion != null) this.Resource.Attributes.Add(AttributeHelper.Attr("service.version", serviceVersion));

            attributes.ForEach(attribute => AttributeHelper.FromOtelAttribute(attribute));

            this.Exporter = exporter;
            exporter.Resources.Add(this);
            this.Scope = scope;
        }

        /// <summary>
        /// Gets or sets the proto buffer representation of this resource.
        /// </summary>
        public Resource Resource { get; set; } = new();

        /// <summary>
        /// Gets or sets the exporter of the resource.
        /// </summary>
        public IOtelExporter Exporter { get; set; }

        /// <summary>
        /// Gets or sets a list of all metrics associated with this resource.
        /// </summary>
        public List<OtelMetricBuffer> Metrics { get; set; } = new();

        /// <summary>
        /// Gets or sets the scope of the resource.
        /// </summary>
        public OtelScopeBuffer Scope { get; set; }

        /// <summary>
        /// Adds a new metric to the resource.
        /// </summary>
        /// <param name="metric">The metric to be added.</param>
        /// <returns>The added metric.</returns>
        public OtelMetricBuffer AddMetric(OtelMetricBuffer metric)
        {
            metric.DataPointAdded += this.OnMetricDataPointAdded;
            this.Metrics.Add(metric);

            return metric;
        }

        /// <summary>
        /// Called when a data point was added to a metric, that is associated with this resource.
        /// </summary>
        /// <param name="sender">The sender of the event. This is the metric, where a data point has been added.</param>
        /// <param name="args">The event args.</param>
        public async void OnMetricDataPointAdded(object? sender, DataPointAddedEventArgs args)
        {
            if (sender != null && sender is OtelMetricBuffer metric)
            {
                await this.Exporter.ResourceMetricWasUpdated(this, metric, args);
            }
        }

        /// <summary>
        /// Create all provided metrics, so that it can be exported via the exporter.
        /// 
        /// The metrics will be blocked, so that no new messages can be added until the metrics
        /// are unblocked again via 
        /// </summary>
        /// <param name="metrics">The metrics to be created.</param>
        /// <returns>The created metric representation.</returns>
        public ExportMetricsServiceRequest CreateMetrics(List<OtelMetricBuffer> metricsCollection)
        {
            var metrics = new ResourceMetrics
            {
                Resource = this.Resource,
            };

            foreach (var metric in metricsCollection)
            {
                metric.Block();
                if (metric.ContainsValues())
                {
                    metrics.ScopeMetrics.Add(metric.CreateMetric(this.Scope));
                }
            }

            var request = new ExportMetricsServiceRequest
            {
                ResourceMetrics = { metrics }
            };

            return request;
        }

        /// <summary>
        /// Unblocks the provided metrics, so that they can process messages again.
        /// </summary>
        /// <param name="metricsCollection">The metrics to be unblocked.</param>
        public void UnblockMetrics(List<OtelMetricBuffer> metricsCollection)
        {
            foreach (var metric in metricsCollection)
            {
                metric.Unblock();
            }
        }

        /// <summary>
        /// Clears the metric buffers.
        /// </summary>
        /// <param name="metrics">The metrics to be cleared.</param>
        public void ClearMetricBuffers(List<OtelMetricBuffer> metrics)
        {
            foreach(var metric in metrics)
            {
                metric.ClearBuffer();
            }
        }
    }
}
