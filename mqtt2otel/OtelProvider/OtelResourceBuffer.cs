using Microsoft.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Proto.Collector.Logs.V1;
using OpenTelemetry.Proto.Collector.Metrics.V1;
using OpenTelemetry.Proto.Collector.Trace.V1;
using OpenTelemetry.Proto.Common.V1;
using OpenTelemetry.Proto.Logs.V1;
using OpenTelemetry.Proto.Metrics.V1;
using OpenTelemetry.Proto.Resource.V1;
using OpenTelemetry.Proto.Trace.V1;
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
            if (serviceName != null) this.Resource.Attributes.Add(AttributeProtoHelper.Attr("service.name", serviceName));
            if (serviceNamespace != null) this.Resource.Attributes.Add(AttributeProtoHelper.Attr("service.namespace", serviceNamespace));
            if (serviceVersion != null) this.Resource.Attributes.Add(AttributeProtoHelper.Attr("service.version", serviceVersion));

            attributes.ForEach(attribute => AttributeProtoHelper.FromOtelAttribute(attribute));

            this.Exporter = exporter;
            exporter.Resources.Add(this);
            this.Scope = scope;
            this.Trace = new OtelTraceBuffer();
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
        /// Gets or sets a list of all spans associated with the resource.
        /// </summary>
        public OtelTraceBuffer Trace { get; private set; } = new();

        /// <summary>
        /// Gets or sets the logging buffer associated with the resource.
        /// </summary>
        public OtelLogBuffer Logging { get; set; } = new(SeverityNumber.Unspecified);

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
        /// Adds a new trace to the resource.
        /// </summary>
        /// <param name="trace">The trace to be added.</param>
        /// <returns>The added trace.</returns>
        public OtelTraceBuffer SetTraceBuffer(OtelTraceBuffer trace)
        {
            this.Trace.SpanAdded -= this.OnSpanAdded;

            trace.SpanAdded += this.OnSpanAdded;
            this.Trace = trace;

            return trace;
        }

        /// <summary>
        /// Sets a new log entry to the resource.
        /// </summary>
        /// <param name="log">The log to be added.</param>
        /// <returns>The added log.</returns>
        public OtelLogBuffer SetLogBuffer(OtelLogBuffer log)
        {
            log.LogAdded -= this.OnLogEntryAdded;

            log.LogAdded += this.OnLogEntryAdded;
            this.Logging = log;

            return log;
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
        /// Called when a span was added to a trace, that is associated with this resource.
        /// </summary>
        /// <param name="sender">The sender of the event. This is the trace, where a data point has been added.</param>
        /// <param name="args">The event args.</param>
        public async void OnSpanAdded(object? sender, SpanAddedEventArgs args)
        {
            if (sender != null && sender is OtelTraceBuffer trace)
            {
                await this.Exporter.ResourceTraceWasUpdated(this, trace, args);
            }
        }

        /// <summary>
        /// Called when a log entry was added to a log, that is associated with this resource.
        /// </summary>
        /// <param name="sender">The sender of the event. This is the log buffer, where an entry has been added.</param>
        /// <param name="args">The event args.</param>
        public async void OnLogEntryAdded(object? sender, LogAddedEventArgs args)
        {
            if (sender != null && sender is OtelLogBuffer log)
            {
                await this.Exporter.ResourceLogWasUpdated(this, log, args);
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
        public async Task<ExportMetricsServiceRequest> CreateMetrics(OtelMetricBuffer[] metricsCollection)
        {
            var metrics = new ResourceMetrics
            {
                Resource = this.Resource,
            };

            foreach (var metric in metricsCollection)
            {
                if (await metric.ContainsValues())
                {
                    metrics.ScopeMetrics.Add(await metric.CreateMetric(this.Scope));
                }
            }

            var request = new ExportMetricsServiceRequest
            {
                ResourceMetrics = { metrics }
            };

            return request;
        }

        /// <summary>
        /// Create all provided traces, so that it can be exported via the exporter.
        /// 
        /// The traces will be blocked, so that no new messages can be added until the metrics
        /// are unblocked again via 
        /// </summary>
        /// <param name="metrics">The metrics to be created.</param>
        /// <returns>The created metric representation.</returns>
        public async Task<ExportTraceServiceRequest> CreateTraces(OtelTraceBuffer[] tracesCollection)
        {
            var resource = new ResourceSpans
            {
                Resource = this.Resource,
            };

            foreach (var trace in tracesCollection)
            {
                if (await trace.ContainsValues())
                {
                    resource.ScopeSpans.Add(await trace.CreateScopeSpans(this.Scope));
                }
            }

            var request = new ExportTraceServiceRequest
            {
                ResourceSpans = { resource }
            };

            return request;
        }

        /// <summary>
        /// Create all provided logs, so that it can be exported via the exporter.
        /// 
        /// The logs will be blocked, so that no new messages can be added until the metrics
        /// are unblocked again via 
        /// </summary>
        /// <param name="metrics">The metrics to be created.</param>
        /// <returns>The created metric representation.</returns>
        public async Task<ExportLogsServiceRequest> CreateLogs(OtelLogBuffer[] logsCollection)
        {
            var resource = new ResourceLogs
            {
                Resource = this.Resource,
            };

            foreach (var log in logsCollection)
            {
                if (await log.ContainsValues())
                {
                    resource.ScopeLogs.Add(await log.CreateScopeLogs(this.Scope));
                }
            }

            var request = new ExportLogsServiceRequest
            {
                ResourceLogs = { resource }
            };

            return request;
        }

        /// <summary>
        /// Unblocks the provided metrics, so that they can process messages again.
        /// </summary>
        /// <param name="metricsCollection">The metrics to be unblocked.</param>
        public void UnblockMetrics(OtelMetricBuffer[] metricsCollection)
        {
            foreach (var metric in metricsCollection)
            {
                metric.Unblock();
            }
        }

        /// <summary>
        /// Unblocks the provided traces, so that they can process messages again.
        /// </summary>
        /// <param name="tracesCollection">The traces to be unblocked.</param>
        public void UnblockTraces(OtelTraceBuffer[] tracesCollection)
        {
            foreach (var trace in tracesCollection)
            {
                trace.Unblock();
            }
        }

        /// <summary>
        /// Unblocks the provided logs, so that they can process messages again.
        /// </summary>
        /// <param name="logsCollection">The logs to be unblocked.</param>
        public void UnblockLogs(OtelLogBuffer[] logsCollection)
        {
            foreach (var log in logsCollection)
            {
                log.Unblock();
            }
        }

        /// <summary>
        /// Clears the metric buffers.
        /// </summary>
        /// <param name="metrics">The metrics to be cleared.</param>
        public void ClearMetricBuffers(OtelMetricBuffer[] metrics)
        {
            foreach (var metric in metrics)
            {
                metric.ClearBuffer();
            }
        }

        /// <summary>
        /// Clears the trace buffers.
        /// </summary>
        /// <param name="metrics">The metrics to be cleared.</param>
        public async Task ClearTraceBuffers(OtelTraceBuffer[] traces)
        {
            foreach (var trace in traces)
            {
                await trace.ClearBuffer();
            }
        }

        /// <summary>
        /// Clears the log buffers.
        /// </summary>
        /// <param name="metrics">The metrics to be cleared.</param>
        public async Task ClearLogBuffers(OtelLogBuffer[] logs)
        {
            foreach (var log in logs)
            {
                await log.ClearBuffer();
            }
        }
    }
}
