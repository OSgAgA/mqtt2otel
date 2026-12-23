using mqtt2otel.Helper;
using mqtt2otel.Manifest;
using mqtt2otel.OtelProvider;
using Newtonsoft.Json;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Schema;

namespace mqtt2otel
{
    /// <summary>
    /// Responsible for creating and managing new open telemetry meters.
    /// </summary>
    public class OtelResourceFactory
    {
        /// <summary>
        /// Maps a connection name to an open telemetry exporter.
        /// </summary>
        private Dictionary<string, IOtelExporter> connectionToExporterMapping = new();

        /// <summary>
        /// An internal list of all already created resources.
        /// 
        /// The format is meters[connectionName][resourceName].
        /// </summary>
        private Dictionary<string, Dictionary<string, OtelResourceBuffer>> resources = new();

        /// <summary>
        /// Contains the available resource scopes.
        /// </summary>
        private IEnumerable<OtelScope> scopes;

        /// <summary>
        /// Contains a mapping from a scope name to its associated scope buffer.
        /// </summary>
        private Dictionary<string, OtelScopeBuffer> nameToScopeMapping { get; set; } = new();

        /// <summary>
        /// Contains a mapping from a connection name to its associated connection.
        /// </summary>
        private Dictionary<string, OtelServerConnection> nameToConnectionMapping { get; set; } = new();

        /// <summary>
        /// Maps a connection to its default meter.
        /// </summary>
        private Dictionary<string, string> connectionToDefaultMapping = new();

        /// <summary>
        /// The mqtt version.
        /// </summary>
        private string version = "0.0.0";

        /// <summary>
        /// The major part of the mqtt version.
        /// </summary>
        private string? majorVersion = null;

        /// <summary>
        /// The minor part of the mqtt version.
        /// </summary>
        private string? minorVersion = null;

        /// <summary>
        /// The factory used for creating new otel exporters.
        /// </summary>
        private IOtelExporterFactory exporterFactory;

        /// <summary>
        /// Registers the provided connections to the factory..
        /// </summary>
        /// <param name="connections">The connection to register.</param>
        public void RegisterOtelConnections(List<OtelServerConnection> connections)
        {
            foreach (var connection in connections)
            {
                this.connectionToExporterMapping[connection.Name] = this.exporterFactory.Create(connection);
                this.nameToConnectionMapping[connection.Name] = connection;
            }
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelResourceFactory"/> class.
        /// </summary>
        /// <param name="scopes">The available scopes from the manifest.</param>
        /// <param name="settings">The application settings.</param>
        /// <param name="exporterFactory">The factory for creating new otel exporters.</param>
        public OtelResourceFactory(IEnumerable<OtelScope> scopes, ApplicationSettings settings, IOtelExporterFactory exporterFactory)
        {
            this.exporterFactory = exporterFactory;

            this.scopes = scopes;
            foreach (var scope in scopes)
            {
                this.nameToScopeMapping[scope.Name] = new OtelScopeBuffer()
                {
                    Name = scope.Name,
                    Version = scope.Version,
                    Attributes = scope.Attributes,
                };
            }
            this.version = settings.Mqtt2OtelVersion;

            var versionSplit = version.Split(".");

            if (versionSplit.Length > 1) majorVersion = versionSplit[0];
            if (versionSplit.Length > 2) minorVersion = versionSplit[1];
        }

        /// <summary>
        /// Gets an existing meter, or creates a new one if the meter does not exist.
        /// </summary>
        /// <param name="otelConnection">The otel connection.</param>
        /// <param name="otelScope">The otel scope.</param>
        /// <returns>The existing or newly created meter.</returns>
        public OtelResourceBuffer GetOrCreateResource(string? otelConnection, string? otelScope)
        {
            string connectionName = otelConnection ?? "unknown connection";

            if (otelConnection == null || !this.connectionToExporterMapping.ContainsKey(connectionName))
            {
                throw new Exception($"Internal error: Cannot create resource. No exporter for connection name: '{otelConnection}' exists.");
            }

            if (!this.nameToConnectionMapping.ContainsKey(connectionName))
            {
                throw new Exception($"Internal error: Cannot find connection for for connection name: '{otelConnection}'.");
            }

            var connection = this.nameToConnectionMapping[connectionName];

            var defaultTags = new List<OtelAttribute>();
            if (this.majorVersion != null) defaultTags.Add(new OtelAttribute("mqtt2otel.version.major", majorVersion));
            if (this.minorVersion != null) defaultTags.Add(new OtelAttribute("mqtt2otel.version.minor", minorVersion));

            if (!resources.ContainsKey(connectionName))
            {
                this.resources[connectionName] = new Dictionary<string, OtelResourceBuffer>();
            }

            if (otelScope == null && !this.connectionToDefaultMapping.ContainsKey(connectionName))
            {
                var query = this.scopes.Where(info => info.OtelConnection == connectionName);

                if (!query.Any())
                {
                    var defaultScope = new OtelScopeBuffer()
                    {
                        Name = connectionName,
                        Version = "1.0"
                    };

                    string defaultMeterName = "mqtt2otel";
                    this.resources[connectionName][defaultMeterName] = new OtelResourceBuffer(connectionToExporterMapping[connectionName],defaultMeterName, connection.ServiceNamespace, this.version, defaultTags, defaultScope);
                    this.connectionToDefaultMapping[connectionName] = defaultMeterName;
                }
                else
                {
                    var scope = query.First();
                    if (scope.ApplyDefaultAttributes)
                    {
                        scope.Attributes.AddRange(defaultTags);
                    }

                    var scopeBuffer = this.nameToScopeMapping[scope.Name];

                    this.resources[connectionName][scope.Name] = new OtelResourceBuffer(connectionToExporterMapping[connectionName], scope.Name, connection.ServiceNamespace, scope.Version, scope.Attributes, scopeBuffer);
                    this.connectionToDefaultMapping[connectionName] = scope.Name;
                }
            }

            string resourceName = otelScope ?? this.connectionToDefaultMapping[connectionName];

            // If resource cannot be found, create a new meter.
            if (!this.resources[connectionName].ContainsKey(resourceName))
            {
                var query = this.scopes.Where(info => info.Name == resourceName);

                // Do we have information about the meter?
                if (query.Any())
                {
                    // yes, then use it to create the new query.
                    var scope = query.First();
                    if (scope.ApplyDefaultAttributes)
                    {
                        scope.Attributes.AddRange(defaultTags);
                    }

                    var scopeBuffer = this.nameToScopeMapping[scope.Name];

                    this.resources[connectionName][resourceName] = new OtelResourceBuffer(connectionToExporterMapping[connectionName], resourceName, connection.ServiceNamespace, scope.Version, scope.Attributes, scopeBuffer);
                }
                else
                {
                    // no, so build new query with default values.
                    var defaultScope = new OtelScopeBuffer()
                    {
                        Name = connectionName,
                        Version = "1.0"
                    };

                    this.resources[connectionName][resourceName] = new OtelResourceBuffer(connectionToExporterMapping[connectionName], resourceName, connection.ServiceNamespace, this.version, defaultTags, defaultScope);
                }
            }

            return this.resources[connectionName][resourceName];
        }

        /// <summary>
        /// Disposes all currently managed meters.
        /// </summary>
        public void DisposeMeters()
        {
            this.connectionToExporterMapping.Clear();
        }
    }
}