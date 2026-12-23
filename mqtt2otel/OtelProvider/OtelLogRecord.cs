using System;
using System.Collections.Generic;
using OpenTelemetry.Proto.Logs.V1;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents a log record, before it is converted to its protobuf representation.
    /// </summary>
    /// <param name="Timestamp">The time at which the event occurred.</param>
    /// <param name="ObservedTimestamp">The time at which the event was observed. Defaults to the time of adding, if <see langword="null"/>.</param>
    /// <param name="SeverityNumber">The severity number.</param>
    /// <param name="SeverityText">The optional original severity text, for example "WARN".</param>
    /// <param name="Body">The body. Supported: <see cref="string"/>, <see cref="bool"/>, <see cref="int"/>, <see cref="long"/>, <see cref="float"/>, <see cref="double"/>, <see cref="decimal"/>, <c>byte[]</c> or <see langword="null"/>.</param>
    /// <param name="Attributes">The attributes associated with the record.</param>
    /// <param name="TraceId">The optional 16 byte trace ID for correlation.</param>
    /// <param name="SpanId">The optional 8 byte span ID for correlation. Requires <paramref name="TraceId"/>.</param>
    /// <param name="Flags">The W3C trace flags, for example 0x01 for sampled.</param>
    public sealed record OtelLogRecord(
        DateTime Timestamp,
        DateTime? ObservedTimestamp,
        SeverityNumber SeverityNumber,
        string? SeverityText,
        object? Body,
        IReadOnlyList<OtelAttribute> Attributes,
        byte[]? TraceId = null,
        byte[]? SpanId = null,
        uint Flags = 0);
}