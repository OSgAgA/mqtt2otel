using mqtt2otel.Manifest;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Repsonsible for creating an otel exporter.
    /// </summary>
    public interface IOtelExporterFactory
    {
        /// <summary>
        /// Creates a new exporter.
        /// </summary>
        /// <param name="connection">The connection containing further information about how to connect to the otel client.</param>
        /// <returns>The created exporter.</returns>
        public IOtelExporter Create(OtelServerConnection connection);
    }
}
