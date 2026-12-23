using Google.Protobuf;
using mqtt2otel.Helper;
using mqtt2otel.Manifest;
using OpenTelemetry.Proto.Trace.V1;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using ProtoSpan = OpenTelemetry.Proto.Trace.V1.Span;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents a buffer for holding otel span data.
    /// </summary>
    public class OtelTraceBuffer : OtelBuffer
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
        /// The buffered spans.
        /// </summary>
        public readonly List<ProtoSpan> Spans = new();

        /// <summary>
        /// The maximum number of spans held by the buffer.
        /// </summary>
        private readonly int maxSpans;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelTraceBuffer"/> class.
        /// </summary>
        /// <param name="maxSpans">The maximum number of spans held by the buffer.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxSpans"/> is not positive.</exception>
        public OtelTraceBuffer(int maxSpans = 10_000)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSpans);
            this.maxSpans = maxSpans;
        }

        /// <summary>
        /// An event that is raised, after a span was added. Raised outside of the buffer lock.
        /// </summary>
        public event EventHandler<SpanAddedEventArgs>? SpanAdded;

        /// <summary>
        /// Adds a span to the buffer.
        /// </summary>
        /// <param name="span">The span to add.</param>
        /// <returns><see langword="true"/> if the span was added; <see langword="false"/> if the buffer is full.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="span"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException">Thrown when IDs have the wrong length or are all zero, the name is empty, or the end time precedes the start time.</exception>
        public async Task<bool> AddSpan(OtelSpan span)
        {
            ArgumentNullException.ThrowIfNull(span);
            var proto = ToProto(span);

            int newCount;

            await this.Block();
            try
            {
                if (this.Spans.Count >= this.maxSpans)
                {
                    return false;
                }

                this.Spans.Add(proto);
                newCount = this.Spans.Count;
            }
            finally { this.Unblock(); }

            this.SpanAdded?.Invoke(this, new SpanAddedEventArgs(newCount, span));
            return true;
        }

        /// <summary>
        /// Tests whether the buffer contains spans.
        /// </summary>
        /// <returns><see langword="true"/> if at least one span is buffered.</returns>
        public async Task<bool> ContainsValues()
        {
            await this.Block();

            try
            {
                return this.Spans.Count > 0;
            }
            finally { this.Unblock(); }
        }

        /// <summary>
        /// Creates scoped spans, so that they can be exported to an otel collector.
        /// The buffer is not cleared afterwards. Call <see cref="ClearBuffer"/> after a successful export.
        /// </summary>
        /// <param name="otelScope">The otel scope.</param>
        /// <returns>The created scoped spans.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="otelScope"/> is <see langword="null"/>.</exception>
        public async Task<ScopeSpans> CreateScopeSpans(OtelScopeBuffer otelScope)
        {
            ArgumentNullException.ThrowIfNull(otelScope);

            await this.Block();
            try
            {
                var scopeSpans = new ScopeSpans { Scope = otelScope.Create() };
                scopeSpans.Spans.AddRange(this.Spans);
                return scopeSpans;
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
                this.Spans.Clear();
            }
            finally { this.Unblock(); }
        }

        /// <summary>
        /// Validates an ID.
        /// </summary>
        /// <param name="id">The ID to validate.</param>
        /// <param name="length">The expected length in bytes.</param>
        /// <param name="name">The name used in exception messages.</param>
        /// <exception cref="ArgumentException">Thrown when the ID is null, has the wrong length or is all zero.</exception>
        private static void ValidateId(byte[]? id, int length, string name)
        {
            if (id is null || id.Length != length)
            {
                throw new ArgumentException($"{name} must be exactly {length} bytes.", name);
            }

            if (Array.TrueForAll(id, b => b == 0))
            {
                throw new ArgumentException($"{name} must not be all zero.", name);
            }
        }

        /// <summary>
        /// Converts a span to its protobuf representation.
        /// </summary>
        /// <param name="span">The span to convert.</param>
        /// <returns>The protobuf span.</returns>
        /// <exception cref="ArgumentException">Thrown when the span is invalid.</exception>
        private static ProtoSpan ToProto(OtelSpan span)
        {
            if (span.Context == null) throw new ArgumentException("Span context may not be null");
            if (!TraceHelper.TryTraceIdToBytes(span.Context.TraceIdAsBytes, out var traceId)) throw new ArgumentException($"Invalid trace id: {span.Context.TraceId}");
            if (!TraceHelper.TrySpanIdToBytes(span.Context.SpanIdAsBytes, out var spanId)) throw new ArgumentException($"Invalid span id: {span.Context.SpanId}");

            byte[]? parentSpanId = null;
            if (span.ParentContext != null)
            {
                if (!TraceHelper.TrySpanIdToBytes(span.ParentContext.Value.SpanId, out parentSpanId)) throw new ArgumentException($"Invalid parent span id: {span.ParentContext.Value.SpanId}");
            }

            ValidateId(traceId, TraceIdLength, nameof(traceId));
            ValidateId(spanId, SpanIdLength, nameof(spanId));
            ArgumentException.ThrowIfNullOrWhiteSpace(span.Name);

            if (span.CompletedAsDateTime < span.StartedAsDateTime)
            {
                throw new ArgumentException("EndTime must not precede StartTime.", nameof(span));
            }

            ArgumentNullException.ThrowIfNull(span.Attributes);
            ArgumentNullException.ThrowIfNull(span.Events);
            ArgumentNullException.ThrowIfNull(span.LinkTo);

            var proto = new ProtoSpan
            {
                TraceId = ByteString.CopyFrom(traceId),
                SpanId = ByteString.CopyFrom(spanId),
                Name = span.Name,
                Kind = span.Kind ?? ProtoSpan.Types.SpanKind.Unspecified,
                StartTimeUnixNano = DateTimeHelper.ToUnixNano(span.StartedAsDateTime ?? DateTime.UtcNow),
                EndTimeUnixNano = DateTimeHelper.ToUnixNano(span.CompletedAsDateTime ?? DateTime.UtcNow),
                Status = new Status { Code = span.Status ?? Status.Types.StatusCode.Unset },
            };

            if (parentSpanId is not null)
            {
                ValidateId(parentSpanId, SpanIdLength, nameof(parentSpanId));
                proto.ParentSpanId = ByteString.CopyFrom(parentSpanId);
            }

            proto.Attributes.AddRange(AttributeProtoHelper.FromOtelAttributes(span.Attributes));

            foreach (var ev in span.Events)
            {
                ArgumentNullException.ThrowIfNull(ev);
                ArgumentException.ThrowIfNullOrWhiteSpace(ev.Name);

                var protoEvent = new ProtoSpan.Types.Event
                {
                    Name = ev.Name,
                    TimeUnixNano = DateTimeHelper.ToUnixNano(ev.TimestampAsDateTime ?? DateTime.UtcNow),
                };
                protoEvent.Attributes.AddRange(AttributeProtoHelper.FromOtelAttributes(ev.Attributes));
                proto.Events.Add(protoEvent);
            }

            foreach (var link in span.LinkTo)
            {
                ArgumentNullException.ThrowIfNull(link.Context);

                if (!TraceHelper.TryTraceIdToBytes(link.Context.TraceIdAsBytes, out var linkTraceId)) throw new ArgumentException($"Invalid trace id: {span.Context.TraceId}");
                if (!TraceHelper.TrySpanIdToBytes(link.Context.SpanIdAsBytes, out var linkSpanId)) throw new ArgumentException($"Invalid span id: {span.Context.SpanId}");
                ValidateId(linkTraceId, TraceIdLength, nameof(linkTraceId));
                ValidateId(linkSpanId, SpanIdLength, nameof(linkSpanId));

                var protoLink = new ProtoSpan.Types.Link
                {
                    TraceId = ByteString.CopyFrom(linkTraceId),
                    SpanId = ByteString.CopyFrom(linkSpanId),
                };

                protoLink.Attributes.AddRange(AttributeProtoHelper.FromOtelAttributes(link.Attributes));
                proto.Links.Add(protoLink);
            }

            return proto;
        }
    }
}