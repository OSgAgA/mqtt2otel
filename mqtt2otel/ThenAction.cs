using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Configuration;
using mqtt2otel.Helper;
using mqtt2otel.Manifest;
using mqtt2otel.Parser;
using System;
using System.Collections.Generic;
using System.Reflection.Metadata;
using System.Text;

namespace mqtt2otel
{
    /// <summary>
    /// Represents the actions that should be exeucted inside a <see cref="ConditionalAction"/>, when the condition is true.
    /// </summary>
    public abstract class ThenAction<T> where T : AttributedNamedIdObject
    {
        /// <summary>
        /// Gets or sets the name, that should be set to the resulting object. Set to null to keep the original value.
        /// </summary>
        public string? Name { get; set; } = null;

        /// <summary>
        /// Gets or sets the signal description.
        /// </summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets a value indicating whether the mesurement should be fully ignored.
        /// </summary>
        public bool Ignore { get; set; } = false;

        /// <summary>
        /// Gets or sets the output that should be created. Set to null to not prduce any output.
        /// </summary>
        public OutputData? Output { get; set; } = null;

        /// <summary>
        /// Gets or sets a value indicating whether the open telemetry attributes should be cleared. This is executed before any new attribute
        /// is added via <see cref="AddAttributes"/>.
        /// </summary>
        public bool ClearAttributes { get; set; } = false;

        /// <summary>
        /// Gets or sets a list of open telemetry attributes that should be added to the signal. Attributes are added
        /// after <see cref="RemoveAttributes"/> have been removed. The attributes will be provided verbatim and will not be parsed.
        /// </summary>
        public List<OtelAttribute> AddAttributes { get; set; } = new();

        /// <summary>
        /// Gets or sets a list of attribute keys, that should be removed from the original message. If the key is not found
        /// on the original message, the key is ignored. Key matching is case sensitive.
        /// </summary>
        public List<string> RemoveAttributes { get; set; } = new();

        /// <summary>
        /// Gets or sets the rules for dealing with mqtt response topics.
        /// </summary>
        public Otel? Response { get; set; } = null;

        /// <summary>
        /// Applies the action on a given rule.
        /// </summary>
        /// <param name="rule">The rule, to which the actions should be applied.</param>
        /// <param name="embeddedParser">The embedded expression parser.</param>   
        /// <param name="context">The current parsing context.</param>
        public abstract void Apply(T rule, IEmbeddedExpressionParser embeddedParser, ParsingContext context);

        /// <summary>
        /// Applies the action on a given rule.
        /// </summary>
        /// <param name="measurement">The otel measurement, to which the action should be applied.</param>
        /// <param name="parser">The embedded expression parser.</param>   
        /// <param name="context">The current parsing context.</param>
        protected void ApplyBaseLogic(T measurement, IEmbeddedExpressionParser parser, ParsingContext context)
        {
            measurement.Description = this.Description == null ? measurement.Description : parser.Expand(this.Description, context);
            measurement.Name = this.Name == null ? measurement.Name : parser.Expand(this.Name, context);

            var attributes = new List<OtelAttribute>();

            if (!this.ClearAttributes)
            {
                foreach (var attribute in measurement.Attributes)
                {
                    if (!this.RemoveAttributes.Contains(attribute.Key))
                    {
                        attributes.Add(attribute);
                    }
                }
            }

            foreach (var attribute in this.AddAttributes)
            {
                OtelAttribute expandedAttribute;

                if (attribute.Value != null)
                {
                    if (attribute.Value is string stringValue)
                    {
                        expandedAttribute = new OtelAttribute(attribute.Key, parser.Expand(stringValue, context));
                    }
                    else
                    {
                        expandedAttribute = new OtelAttribute(attribute.Key, attribute.Value);
                    }

                    attributes.Add(expandedAttribute);
                }
            }

            measurement.Attributes = attributes;
        }
    }
}
