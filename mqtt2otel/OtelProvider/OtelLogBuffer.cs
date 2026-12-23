using Google.Protobuf;
using mqtt2otel.Helper;
using OpenTelemetry.Proto.Common.V1;
using OpenTelemetry.Proto.Logs.V1;
using System;
using System.Collections.Generic;
using System.Threading;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents a buffer for holding otel log data.
    /// </summary>
    public class OtelLogBuffer : OtelBuffer
    {
        /// <summary>
        /// The length of a trace ID in bytes.
        /// </summary>
        private const int TraceIdLength = 16;

        /// <summary>
        /// The length of a span ID in bytes.
        /// </summary>
        private const int SpanIdLength = 8;

        /// <summary>
        /// The maximum number of records held by the buffer.
        /// </summary>
        private readonly int maxRecords;

        /// <summary>
        /// The maximum length of string and byte bodies. Longer bodies are truncated.
        /// </summary>
        private readonly int maxBodyLength;

        /// <summary>
        /// The minimum severity number that should be logged.
        /// </summary>
        private SeverityNumber minimumLogSeverity;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelLogBuffer"/> class.
        /// </summary>
        /// <param name="maxRecords">The maximum number of records held by the buffer.</param>
        /// <param name="maxBodyLength">The maximum body length. Longer bodies are truncated.</param>
        /// <param name="minimumLogSeverity">The minimum severity number that should be logged.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a parameter is not positive.</exception>
        public OtelLogBuffer(SeverityNumber minimumLogSeverity, int maxRecords = 10_000, int maxBodyLength = 64 * 1024)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRecords);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBodyLength);
            this.minimumLogSeverity = minimumLogSeverity;
            this.maxRecords = maxRecords;
            this.maxBodyLength = maxBodyLength;
        }

        /// <summary>
        /// The buffered log records.
        /// </summary>
        public readonly List<OpenTelemetry.Proto.Logs.V1.LogRecord> Records = new();

        /// <summary>
        /// An event that is raised, after a record was added. Raised outside of the buffer lock.
        /// </summary>
        public event EventHandler<LogAddedEventArgs>? LogAdded;

        /// <summary>
        /// Adds a log record to the buffer.
        /// </summary>
        /// <param name="record">The record to add.</param>
        /// <returns><see langword="true"/> if the record was added; <see langword="false"/> if the buffer is full.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="record"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">Thrown when the record contains invalid IDs, an undefined severity or an unsupported body type.</exception>
        public async Task<bool> AddLogRecord(OtelLogRecord record)
        {
            ArgumentNullException.ThrowIfNull(record);

            if (record.SeverityNumber < this.minimumLogSeverity) return true;

            var proto = this.ToProto(record);

            int newCount;
            await this.Block();
            try
            {
                if (this.Records.Count >= this.maxRecords)
                {
                    return false;
                }

                this.Records.Add(proto);
                newCount = this.Records.Count;
            }
            finally { this.Unblock(); }

            this.LogAdded?.Invoke(this, new LogAddedEventArgs(newCount));
            return true;
        }

        /// <summary>
        /// Tests whether the buffer contains records.
        /// </summary>
        /// <returns><see langword="true"/> if at least one record is buffered.</returns>
        public async Task<bool> ContainsValues()
        {
            await this.Block();

            try
            {
                return this.Records.Count > 0;
            }
            finally { this.Unblock(); }
        }

        /// <summary>
        /// Creates scoped logs, so that they can be exported to an otel collector.
        /// The buffer is not cleared afterwards. Call <see cref="ClearBuffer"/> after a successful export.
        /// </summary>
        /// <param name="otelScope">The otel scope.</param>
        /// <returns>The created scoped logs.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="otelScope"/> is <see langword="null"/>.</exception>
        public async Task<ScopeLogs> CreateScopeLogs(OtelScopeBuffer otelScope)
        {
            ArgumentNullException.ThrowIfNull(otelScope);

            await this.Block();
            try
            {
                var scopeLogs = new ScopeLogs { Scope = otelScope.Create() };
                scopeLogs.LogRecords.AddRange(this.Records);
                return scopeLogs;
            }
            finally { this.Unblock(); }
        }

        /// <summary>
        /// Clears the buffer.
        /// </summary>
        public async Task ClearBuffer()
        {
            await this.Block();
            try
            {
                this.Records.Clear();
            }
            finally { this.Unblock(); }
        }

        /// <summary>
        /// Validates an ID.
        /// </summary>
        /// <param name="id">The ID to validate.</param>
        /// <param name="length">The expected length in bytes.</param>
        /// <param name="name">The name used in exception messages.</param>
        /// <exception cref="ArgumentException">Thrown when the ID has the wrong length or is all zero.</exception>
        private static void ValidateId(byte[] id, int length, string name)
        {
            if (id.Length != length)
            {
                throw new ArgumentException($"{name} must be exactly {length} bytes.", name);
            }

            if (Array.TrueForAll(id, b => b == 0))
            {
                throw new ArgumentException($"{name} must not be all zero.", name);
            }
        }

        /// <summary>
        /// Converts a log record to its protobuf representation.
        /// </summary>
        /// <param name="record">The record to convert.</param>
        /// <returns>The protobuf log record.</returns>
        /// <exception cref="ArgumentException">Thrown when the record is invalid.</exception>
        private LogRecord ToProto(OtelLogRecord record)
        {
            if (!Enum.IsDefined(record.SeverityNumber))
            {
                throw new ArgumentException("SeverityNumber is not a defined value.", nameof(record));
            }

            ArgumentNullException.ThrowIfNull(record.Attributes);

            var proto = new LogRecord
            {
                TimeUnixNano = DateTimeHelper.ToUnixNano(record.Timestamp),
                ObservedTimeUnixNano = DateTimeHelper.ToUnixNano(record.ObservedTimestamp ?? DateTime.UtcNow),
                SeverityNumber = record.SeverityNumber,
                Flags = record.Flags,
            };

            if (!string.IsNullOrEmpty(record.SeverityText))
            {
                proto.SeverityText = record.SeverityText;
            }

            var body = this.ToAnyValue(record.Body);
            if (body is not null)
            {
                proto.Body = body;
            }

            proto.Attributes.AddRange(AttributeProtoHelper.FromOtelAttributes(record.Attributes));

            if (record.SpanId is not null && record.TraceId is null)
            {
                throw new ArgumentException("SpanId requires TraceId.", nameof(record));
            }

            if (record.TraceId is not null)
            {
                ValidateId(record.TraceId, TraceIdLength, nameof(record.TraceId));
                proto.TraceId = ByteString.CopyFrom(record.TraceId);
            }

            if (record.SpanId is not null)
            {
                ValidateId(record.SpanId, SpanIdLength, nameof(record.SpanId));
                proto.SpanId = ByteString.CopyFrom(record.SpanId);
            }

            return proto;
        }

        /// <summary>
        /// Converts a body value to an <see cref="AnyValue"/>.
        /// </summary>
        /// <param name="body">The body value.</param>
        /// <returns>The converted value, or <see langword="null"/> if <paramref name="body"/> is <see langword="null"/>.</returns>
        /// <exception cref="ArgumentException">Thrown when the body type is not supported.</exception>
        private AnyValue? ToAnyValue(object? body)
        {
            return body switch
            {
                null => null,
                string s => new AnyValue { StringValue = s.Length > this.maxBodyLength ? s[..this.maxBodyLength] : s },
                bool b => new AnyValue { BoolValue = b },
                int i => new AnyValue { IntValue = i },
                long l => new AnyValue { IntValue = l },
                float f => new AnyValue { DoubleValue = f },
                double d => new AnyValue { DoubleValue = d },
                decimal m => new AnyValue { DoubleValue = (double)m },
                byte[] bytes => new AnyValue
                {
                    BytesValue = ByteString.CopyFrom(bytes, 0, Math.Min(bytes.Length, this.maxBodyLength)),
                },
                _ => throw new ArgumentException($"Unsupported body type '{body.GetType()}'.", nameof(body)),
            };
        }
    }
}