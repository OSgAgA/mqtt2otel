using Microsoft.Extensions.Logging;
using mqtt2otel.Manifest;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    public class OtelExporterFactory : IOtelExporterFactory
    {
        /// <summary>
        /// The internal logger used inside the exporters.
        /// </summary>
        private readonly ILogger<OtelExporter> internalLogger;

        /// <summary>
        /// Initializes a new instance of the <see cref="DebugOtelExporterFactory"/> class.
        /// </summary>
        /// <param name="internalLogger">The internal logger used inside the exporters.</param>
        public OtelExporterFactory(ILogger<OtelExporter> internalLogger)
        {
            this.internalLogger = internalLogger;
        }
        /// <summary>
        /// Creates a new exporter.
        /// </summary>
        /// <param name="connection">The connection containing further information about how to connect to the otel client.</param>
        /// <returns>The created exporter.</returns>
        public IOtelExporter Create(OtelServerConnection connection)
        {
            return new OtelExporter(this.internalLogger, connection);
        }
    }
}
