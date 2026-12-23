using Microsoft.Extensions.Logging;
using mqtt2otel.Helper;
using mqtt2otel.Shated;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace mqtt2otel.Manifest
{
    /// <summary>
    /// Provides an open telemetry server connection.
    /// </summary>
    public class OtelServerConnection : NamedIdObject
    {
        /// <summary>
        /// Gets or sets the service name that will be used when connecting to the server.
        /// </summary>
        public string ServiceName { get; set; } = "mqtt2otel";

        /// <summary>
        /// Gets or sets the service version that will be used when connecting to the server.
        /// </summary>
        public string ServiceVersion { get; set; } = "1.0.0";

        /// <summary>
        /// Gets or sets the service namespace.
        /// </summary>
        public string? ServiceNamespace { get; set; } = null;

        /// <summary>
        /// Gets or sets the open telemetry server endpoint.
        /// </summary>
        public OtelServerEndpoint Endpoint { get; set; } = new();

        /// <summary>
        /// Gets or sets a prefix that will be prepended to the client id used to connect to the server. This helps in tracking down issues,
        /// when mutliple connections to clients are active.
        /// </summary>
        public string ClientPrefix { get; set; } = ApplicationStringConstants.ApplicationName;

        /// <summary>
        /// Gets or sets the export protocoll that should be used when connecting to the server.
        /// </summary>
        public OtlpExportProtocol OtlpExportProtocol { get; set; } = OtlpExportProtocol.HttpProtobuf;

        /// <summary>
        /// Gets or sets the export processor type used when connecting to the server.
        /// </summary>
        public ExportProcessorType ExportProcessorType { get; set; } = ExportProcessorType.Batch;

        /// <summary>
        /// Gets or sets the minimum log level that will be reported to the otel endpoint.
        /// </summary>
        public LogLevel MinimumLogLevel { get; set; } = LogLevel.Information;

        /// <summary>
        /// Gets or sets the scrape interval in milliseconds for the periodic metric reader. Set to null to use default
        /// value.
        /// </summary>
        public int? PeriodicExportIntervalInMs { get; set; } = null;

        /// <summary>
        /// Gets or sets the timeout in milliseconds for the periodic metric reader. Set to null to use default
        /// value.
        /// </summary>
        public int? PeriodicExportTimeoutInMs { get; set; } = null;

        /// <summary>
        /// Gets or sets the temporality preference of the metric reader.
        /// </summary>
        public MetricReaderTemporalityPreference TemporalityPreference { get; set; } = MetricReaderTemporalityPreference.Cumulative;

        /// <summary>
        /// The maximum amount of datapoints, that are kept in the buffer before the message is send, when <see cref="ExportProcessorType.Batch"/> is used.
        /// </summary>
        public int BatchSize { get; set; } = 100;

        /// <summary>
        /// Validates the object.
        /// </summary>
        /// <param name="result">The validation results.</param>
        public void Validate(ValidationResult result)
        {
            this.Name = this.Name.Trim();

            if (this.Name.Contains('"')) result.AddError("OtelConnection name must not contain a '\"' character.");
            if (this.Name.Contains("'")) result.AddError("OtelConnection name must not contain a ' character.");
            if (this.Name.Contains("*")) result.AddError("OtelConnection name must not contain a * character.");
            if (this.Name.Contains("?")) result.AddError("OtelConnection name must not contain a ? character.");
            if (this.Name.Length > 128) result.AddError("OtelConnection name must not be longer than 128 characters.");
            if (this.Name.Contains("\n") || this.Name.Contains("\r")) result.AddError("OtelConnection name must not contain a new line or carriage return.");

            this.Endpoint.Validate("Otel server connection", result);
        }

        /// <summary>
        /// Converts the object to a <see cref="OtelServerConnectionInfo"/>.
        /// </summary>
        /// <returns>The newly created object.</returns>
        public OtelServerConnectionInfo ToConnectionInfo()
        {
            return new OtelServerConnectionInfo()
            {
                Name = this.Name,
                MinimumLogLevel = this.MinimumLogLevel.ToString(),
                ServiceName = this.ServiceName,
                ServiceNamespace = this.ServiceNamespace,
                ServiceVersion = this.ServiceVersion,
                EndpointAddress = this.Endpoint.FullAddress
            };

        }
    }
}
