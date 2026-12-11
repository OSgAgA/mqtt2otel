using mqtt2otel.Helper;
using mqtt2otel.Manifest;
using MQTTnet;
using OpenTelemetry.Proto.Common.V1;
using OpenTelemetry.Proto.Metrics.V1;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Intrinsics.Arm;
using System.Security.Principal;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents a buffer for holding otel metric data.
    /// </summary>
    /// <param name="name">The meter name.</param>
    /// <param name="description">The meter description.</param>
    /// <param name="unit">The unit of the meter.</param>
    /// <param name="attributes">The attributes associated with the meter.</param>
    /// <param name="instrument">The meter instrument.</param>
    /// <param name="signalDataType">The signal data type.</param>
    /// <param name="buckets">The buckets for a histogram data type. Will be ignored, if other instrument is used.</param>
    public class OtelMetricBuffer(string name, string description, string unit, List<OtelAttribute> attributes, OtelMetricInstrument instrument, SignalDataType signalDataType, double[]? buckets = null)
    {
        /// <summary>
        /// Ensures, that no two threads access the buffer at the same time.
        /// </summary>
        private readonly Lock accessGate = new();

        /// <summary>
        /// The buffer for all numerical data points.
        /// </summary>
        public List<NumberDataPoint> NumberDataPoints { get; set; } = new();

        /// <summary>
        /// Maps a set of attributes to a <see cref="HistogramAccumulator"/>.
        /// </summary>
        private Dictionary<AttributeSetKey, HistogramAccumulator> attributeToAccumulatorMapping = new();

        /// <summary>
        /// The current data point count.
        /// </summary>
        private int count = 0;

        /// <summary>
        /// A value indicating whether the instrument is async.
        /// </summary>
        private bool isAsync = (instrument == OtelMetricInstrument.AsynchronousCounter || instrument == OtelMetricInstrument.AsynchronousGauge
                             || instrument == OtelMetricInstrument.AsynchronousUpDownCounter || instrument == OtelMetricInstrument.Histogram);

        /// <summary>
        /// Gets or sets the name of the meter.
        /// </summary>
        public string Name { get; set; } = name;

        /// <summary>
        /// Gets or sets the description of the meter.
        /// </summary>
        public string Description { get; set; } = description;

        /// <summary>
        /// Gets or sets the unit of the meter.
        /// </summary>
        public string Unit { get; set; } = unit;

        /// <summary>
        /// Gets or sets the attributes associated with the meter.
        /// </summary>
        public List<OtelAttribute> Attributes { get; set; } = attributes;

        /// <summary>
        /// Gets or sets the instrument.
        /// </summary>
        public OtelMetricInstrument Instrument { get; set; } = instrument;

        /// <summary>
        /// Gets or sets the data type of the values.
        /// </summary>
        public SignalDataType SignalDataType { get; set; } = signalDataType;

        /// <summary>
        /// Gets or sets the buckets for histograms, will be ignored if <see cref="Instrument"/> is not <see cref="OtelMetricInstrument.Histogram"/>.
        /// </summary>
        public double[]? Buckets { get; set; } = buckets;

        /// <summary>
        /// An event that will be called, when a new data point was added.
        /// </summary>
        public event EventHandler<DataPointAddedEventArgs>? DataPointAdded;

        /// <summary>
        /// Adds a new datapoint.
        /// </summary>
        /// <typeparam name="T">The type of the data point.</typeparam>
        /// <param name="timestamp">The timestamp, for which this measurement is valid.</param>
        /// <param name="value">The value.</param>
        /// <param name="attributes">The associated attributes.</param>
        public void AddDatapoint<T>(DateTime timestamp, T value, List<OtelAttribute> attributes) where T : notnull
        {
            lock (accessGate)
            {
                if (this.Instrument == OtelMetricInstrument.Histogram)
                {
                    var attributeSetKey = new AttributeSetKey(attributes);
                    if (!this.attributeToAccumulatorMapping.ContainsKey(attributeSetKey))
                    {
                        this.attributeToAccumulatorMapping[attributeSetKey] = new HistogramAccumulator(this.Buckets, attributes.ToProtoKeyValue().ToArray());
                    }

                    this.attributeToAccumulatorMapping[attributeSetKey].Record(timestamp, Convert.ToDouble(value));

                }
                else
                {
                    var dataPoint = new NumberDataPoint();

                    if (typeof(T) == typeof(int) || typeof(T) == typeof(long))
                    {
                        dataPoint.AsInt = Convert.ToInt64(value);
                    }
                    else if (typeof(T) == typeof(float) || typeof(T) == typeof(double) || typeof(T) == typeof(decimal))
                    {
                        dataPoint.AsDouble = Convert.ToDouble(value);
                    } 
                    else
                    {
                        return;
                    }

                    dataPoint.TimeUnixNano = DateTimeHelper.ToUnixNano(timestamp);
                    dataPoint.Attributes.AddRange(attributes.ToProtoKeyValue());

                    this.NumberDataPoints.Add(dataPoint);
                }

                if (this.DataPointAdded != null)
                {
                    var args = new DataPointAddedEventArgs(this.isAsync, ++this.count);
                    this.DataPointAdded(this, args);
                }
            }
        }

        /// <summary>
        /// Tests whether the buffer contains data points.
        /// </summary>
        /// <returns></returns>
        public bool ContainsValues()
        {
            lock (accessGate)
            {
                return this.count > 0;
            }
        }

        /// <summary>
        /// Blocks the buffer.
        /// </summary>
        public void Block()
        {
            accessGate.Enter();
        }

        /// <summary>
        /// Unblocks the buffer.
        /// </summary>
        public void Unblock()
        {
            accessGate.Exit();
        }

        /// <summary>
        /// Creates metrics, so that they can be exported to an otel collector.
        /// 
        /// The buffer is not cleared afterwards. Please ensure that the buffer is cleared, after 
        /// data has been exported successfuly.
        /// </summary>
        /// <param name="otelScope">The otel scope.</param>
        /// <returns>The created scoped metrics.</returns>
        public ScopeMetrics CreateMetric(OtelScopeBuffer otelScope)
        {
            lock (accessGate)
            {
                var metric = new Metric
                {
                    Name = this.Name,
                    Description = this.Description,
                    Unit = this.Unit,
                };

                switch (this.Instrument)
                {
                    case OtelMetricInstrument.Gauge:
                        metric.Gauge = new Gauge();
                        metric.Gauge.DataPoints.Add(this.NumberDataPoints);
                        break;
                    case OtelMetricInstrument.AsynchronousGauge:
                        metric.Gauge = new Gauge();
                        metric.Gauge.DataPoints.Add(this.NumberDataPoints);
                        break;
                    case OtelMetricInstrument.Counter:
                        metric.Sum = new Sum
                        {
                            AggregationTemporality = AggregationTemporality.Delta,
                            IsMonotonic = true,
                            DataPoints = { this.NumberDataPoints }
                        };

                        break;
                    case OtelMetricInstrument.AsynchronousCounter:
                        metric.Sum = new Sum
                        {
                            AggregationTemporality = AggregationTemporality.Delta,
                            IsMonotonic = true,
                            DataPoints = { this.NumberDataPoints }
                        };
                        break;
                    case OtelMetricInstrument.UpDownCounter:
                        metric.Sum = new Sum
                        {
                            AggregationTemporality = AggregationTemporality.Delta,
                            IsMonotonic = false,
                            DataPoints = { this.NumberDataPoints }
                        };
                        break;
                    case OtelMetricInstrument.AsynchronousUpDownCounter:
                        metric.Sum = new Sum
                        {
                            AggregationTemporality = AggregationTemporality.Delta,
                            IsMonotonic = false,
                            DataPoints = { this.NumberDataPoints }
                        };
                        break;
                    case OtelMetricInstrument.Histogram:
                        metric.Histogram = new Histogram
                        {
                            AggregationTemporality = AggregationTemporality.Delta,
                        };

                        foreach (var accumulator in this.attributeToAccumulatorMapping.Values)
                        {
                            metric.Histogram.DataPoints.Add(accumulator.CreateDataPoint());
                        }
                        break;
                    default:
                        break;
                }

                var scopedMetric = new ScopeMetrics()
                {
                    Metrics = { metric },
                    Scope = otelScope.Create()
                };
                
                return scopedMetric;
            }
        }

        /// <summary>
        /// Clears the buffer.
        /// </summary>
        public void ClearBuffer()
        {
            this.NumberDataPoints.Clear();
            this.attributeToAccumulatorMapping.Clear();
            this.count = 0;
        }
    }
}
