using mqtt2otel.Manifest;
using System;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Provides data for the <see cref="OtelTraceBuffer.SpanAdded"/> event.
    /// </summary>
    /// <param name="count">The span count in the buffer after the span was added.</param>
    /// <param name="span">The added span.</param>
    public sealed class SpanAddedEventArgs(int count, OtelSpan span) : EventArgs
    {
        /// <summary>
        /// Gets the span count in the buffer after the span was added.
        /// </summary>
        public int Count { get; } = count;

        /// <summary>
        /// Gets the span that was added.
        /// </summary>
        public OtelSpan Span { get; } = span;
    }
}