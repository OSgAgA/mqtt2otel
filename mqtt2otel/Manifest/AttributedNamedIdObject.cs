using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Manifest
{
    /// <summary>
    /// Represents a <see cref="NamedIdObject"/> with attributes.
    /// </summary>
    public class AttributedNamedIdObject : NamedIdObject
    {
        /// <summary>
        /// Gets or sets all attributes that will be applied to the metric.
        /// </summary>
        public List<OtelAttribute> Attributes { get; set; } = new List<OtelAttribute>();
    }
}
