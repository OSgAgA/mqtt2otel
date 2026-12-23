using OpenTelemetry.Proto.Common.V1;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Buffers an otel scope.
    /// </summary>
    public class OtelScopeBuffer
    {
        /// <summary>
        /// Gets or sets the name of the scope.
        /// </summary>
        public string? Name { get; set; }

        /// <summary>
        /// Gets or sets the version of the scope.
        /// </summary>
        public string? Version { get; set; }

        /// <summary>
        /// Gets or sets the attributes associated with the scope.
        /// </summary>
        public List<OtelAttribute> Attributes { get; set; } = new();

        /// <summary>
        /// Gets or sets the proto buffer <see cref="InstrumentationScope"/> representation of this scope.
        /// </summary>
        private InstrumentationScope? otelScope;

        /// <summary>
        /// Creates a new proto buffer representation of this scope, that can be send to the otel collector.
        /// </summary>
        /// <returns></returns>
        public InstrumentationScope Create()
        {
            if (this.otelScope != null) return this.otelScope;

            var scope = new InstrumentationScope()
            {
                Name = this.Name,
                Version = this.Version,
            };

            this.Attributes.ForEach(attribute => scope.Attributes.Add(AttributeProtoHelper.Attr(attribute.Key, attribute.Value.ToString() ?? string.Empty)));
            this.otelScope = scope;

            return scope;
        }
    }
}
