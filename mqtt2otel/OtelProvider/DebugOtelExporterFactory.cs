using mqtt2otel.Manifest;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    public class DebugOtelExporterFactory : IOtelExporterFactory
    {
        /// <summary>
        /// A list of all created exporters.
        /// </summary>
        public List<IOtelExporter> Exporters { get; set; } = new();

        /// <summary>
        /// Creates a new exporter.
        /// </summary>
        /// <param name="connection">The connection containing further information about how to connect to the otel client.</param>
        /// <returns>The created exporter.</returns>
        public IOtelExporter Create(OtelServerConnection connection)
        {
            var exporter = new DebugOtelExporter(connection);
            this.Exporters.Add(exporter);

            return exporter;
        }
    }
}
