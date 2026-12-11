using mqtt2otel.Helper;
using mqtt2otel.OtelProvider;
using mqtt2otel.Shared.Helper;
using mqtt2otel.Shated;
using OpenTelemetry.Metrics;
using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace mqtt2otel.Metadata
{
    /// <summary>
    /// Represents the expectation for a metric test result.
    /// </summary>
    public class MetricTestData
    {
        /// <summary>
        /// Gets or sets the expected name of the metric.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected otel server that delivered the metric.
        /// </summary>
        public string OtelServer { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected meter name.
        /// </summary>
        public string ScopeName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected meter tags.
        /// </summary>
        public IEnumerable<KeyValuePair<string, object?>>? ScopeTags { get; set; } = new List<KeyValuePair<string, object?>>();

        /// <summary>
        /// Gets or sets the expected meter version.
        /// </summary>
        public string ScopeVersion { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected description.
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected unit.
        /// </summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the expected metric type.
        /// </summary>
        public MetricType MetricType { get; set; } = new MetricType();

        /// <summary>
        /// Gets or sets the expected metric points.
        /// </summary>
        public List<MetricPointTestData> MetricPoints { get; set; } = new();

        /// <summary>
        /// Gets or sets the server connection.
        /// </summary>
        public OtelServerConnectionInfo Connection { get; set; } = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="MetricTestData"/> class.
        /// 
        /// This constructor is for serialization only and should not be called directly.
        /// </summary>
        public MetricTestData() { }

        /// <summary>
        /// Creates a new list of <see cref="MetricTestData"/> from <see cref="OtelMetricBuffer"/>.
        /// </summary>
        /// <param name="metrics">The metrics representing the expected result.</param>
        public static List<MetricTestData> FromExporters(List<IOtelExporter> exporters)
        {
            var result = new List<MetricTestData>();

            foreach (var exporter in exporters)
            {
                foreach (var resource in exporter.Resources)
                {
                    foreach (var metric in resource.Metrics)
                    {
                        var newMetric = new MetricTestData();
                        newMetric.Name = metric.Name;
                        newMetric.Connection = new OtelServerConnectionInfo()
                        {
                            Name = exporter.Connection.Name,
                            MinimumLogLevel = exporter.Connection.MinimumLogLevel.ToString(),
                            ServiceName = exporter.Connection.ServiceName,
                            ServiceNamespace = exporter.Connection.ServiceNamespace,
                            ServiceVersion = exporter.Connection.ServiceVersion,
                            EndpointAddress = exporter.Connection.Endpoint.FullAddress
                        };
                        newMetric.OtelServer = exporter.Connection.Name;
                        newMetric.ScopeVersion = resource.Scope.Version ?? string.Empty;
                        newMetric.ScopeName = resource.Scope.Name ?? string.Empty;
                        newMetric.ScopeTags = resource.Scope.Attributes.ToKeyValuePairs();
                        newMetric.Description = metric.Description;
                        newMetric.Unit = metric.Unit;

                        switch (metric.Instrument)
                        {
                            case Manifest.OtelMetricInstrument.Gauge:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongGauge;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleGauge;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.AsynchronousGauge:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongGauge;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleGauge;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.Counter:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongSum;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleSum;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.AsynchronousCounter:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongSum;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleSum;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.UpDownCounter:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongSumNonMonotonic;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleSumNonMonotonic;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.AsynchronousUpDownCounter:
                                if (metric.SignalDataType.IsInteger())
                                {
                                    newMetric.MetricType = MetricType.LongSumNonMonotonic;
                                }
                                else
                                {
                                    newMetric.MetricType = MetricType.DoubleSumNonMonotonic;
                                }
                                break;
                            case Manifest.OtelMetricInstrument.Histogram:
                                newMetric.MetricType = MetricType.Histogram;
                                break;
                            default:
                                break;
                        }

                        if (metric.Instrument == Manifest.OtelMetricInstrument.Histogram)
                        {
                            throw new NotImplementedException();
                        }
                        else
                        {
                            foreach (var dataPoint in metric.NumberDataPoints)
                            {
                                var value = metric.SignalDataType.IsInteger() ? dataPoint.AsInt : dataPoint.AsDouble;
                                var point = new MetricPointTestData(value, DateTimeHelper.UnixNanoToDateTimeOffset(dataPoint.TimeUnixNano), DateTimeHelper.UnixNanoToDateTimeOffset(dataPoint.TimeUnixNano));
                                foreach (var attribute in dataPoint.Attributes)
                                {
                                    if (attribute.Value.HasIntValue) point.Tags.Add(attribute.Key, attribute.Value.IntValue);
                                    if (attribute.Value.HasDoubleValue) point.Tags.Add(attribute.Key, attribute.Value.DoubleValue);
                                    if (attribute.Value.HasBoolValue) point.Tags.Add(attribute.Key, attribute.Value.BoolValue);
                                    if (attribute.Value.HasStringValue) point.Tags.Add(attribute.Key, attribute.Value.StringValue);
                                }

                                newMetric.MetricPoints.Add(point);
                            }
                        }
                        result.Add(newMetric);
                    }
                }
            }

            return result;
        }
    }
}
