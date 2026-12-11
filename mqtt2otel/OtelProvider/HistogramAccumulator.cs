
using mqtt2otel.Helper;
using OpenTelemetry.Proto.Common.V1;
using OpenTelemetry.Proto.Metrics.V1;
using System.Diagnostics.Metrics;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Accumulates all values for a histogram stream.
    /// 
    /// A stream is identified by all measurements that share the same attributes.
    /// </summary>
    public sealed class HistogramAccumulator
    {
        /// <summary>
        /// The histogram buckets.
        /// 
        /// Default buckets as defined in https://github.com/open-telemetry/opentelemetry-specification/blob/v1.14.0/specification/metrics/sdk.md#explicit-bucket-histogram-aggregation.
        /// </summary>
        public double[] Buckets = [0, 5, 10, 25, 50, 75, 100, 250, 500, 750, 1000, 2500, 5000, 7500, 10000];

        /// <summary>
        /// Contains a count for each bucket, including the overrun bucket.
        /// </summary>
        public ulong[] BucketCounts;

        /// <summary>
        /// The total count of measurements inside all buckets.
        /// </summary>
        public ulong Count;

        /// <summary>
        /// The sum of all values in all buckets.
        /// </summary>
        public double Sum;

        /// <summary>
        /// The minimum value in all buckets.
        /// </summary>
        public double Min = double.PositiveInfinity;

        /// <summary>
        /// The maximum value in all buckets.
        /// </summary>
        public double Max = double.NegativeInfinity;

        /// <summary>
        /// The timestamp of the first measure.
        /// </summary>
        public ulong WindowStart = 0;

        /// <summary>
        /// The timestamp of the last measure.
        /// </summary>
        public ulong WindowEnd = 0;

        /// <summary>
        /// The attributes represented by this stream.
        /// </summary>
        public KeyValue[] Attributes;

        /// <summary>
        /// Initializes a new instance of the <see cref="HistogramAccumulator"/> class.
        /// </summary>
        /// <param name="buckets">The available buckets. Set to null to use the default buckets.</param>
        /// <param name="attributes">The attributes represented by this accumulator.</param>
        public HistogramAccumulator(double[]? buckets, KeyValue[] attributes)
        {
            if (buckets != null) this.Buckets = buckets;
            this.BucketCounts = new ulong[this.Buckets.Length+1];
            this.Attributes = attributes;
        }

        /// <summary>
        /// Record a new measurement.
        /// </summary>
        /// <param name="timestamp">The measurement timestamp.</param>
        /// <param name="value">The measurement value.</param>
        public void Record(DateTime timestamp, double value)
        {
            int i = Array.BinarySearch(this.Buckets, value);
            if (i < 0) i = ~i;               // BinarySearch returns the exact index on a match, which is correct for inclusive upper bounds.
                                             // If index is negative, it means, that the value is not found inside the array and i is the 
                                             // bitwise complement of the index of the first element that is larger than the value.
            this.BucketCounts[i]++;
            this.Count++; 
            this.Sum += value;
            if (value < this.Min) this.Min = value;
            if (value > this.Max) this.Max = value;

            ulong ts = DateTimeHelper.ToUnixNano(timestamp);

            if (WindowStart == 0)
            {
                this.WindowStart = ts;
                this.WindowEnd = ts;
            } else
            {
                if (ts < this.WindowStart) this.WindowStart = ts;
                if (ts > this.WindowEnd) this.WindowEnd = ts;
            }
        }

        /// <summary>
        /// Create a protobuf datapoint that can be exported to an otel endpoint.
        /// </summary>
        /// <returns></returns>
        public HistogramDataPoint CreateDataPoint()
        {
            var dataPoint = new HistogramDataPoint
            {
                StartTimeUnixNano = this.WindowStart,
                TimeUnixNano = this.WindowEnd,   // your external timestamp
                Count = this.Count,
                Sum = this.Sum,
                Min = this.Min,
                Max = this.Max,
            };

            dataPoint.ExplicitBounds.AddRange(this.Buckets);
            dataPoint.BucketCounts.AddRange(this.BucketCounts);
            dataPoint.Attributes.AddRange(this.Attributes);

            return dataPoint;
        }
    }
}
