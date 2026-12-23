using mqtt2otel.Manifest;
using OpenTelemetry.Proto.Trace.V1;
using System;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Provides data for the <see cref="OtelLogBuffer.LogAdded"/> event.
    /// </summary>
    /// <param name="count">The record count in the buffer after the record was added.</param>
    public sealed class LogAddedEventArgs(int count) : EventArgs
    {
        /// <summary>
        /// Gets the record count in the buffer after the record was added.
        /// </summary>
        public int Count { get; } = count;
    }
}