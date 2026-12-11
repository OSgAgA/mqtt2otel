using OpenTelemetry.Proto.Common.V1;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    public static class AttributeHelper
    {
        /// <summary>
        /// Creates a key value pair as used in otel attributes.
        /// </summary>
        /// <param name="key">The attribute key.</param>
        /// <param name="value">The attribute value.</param>
        /// <returns>The created KeyValue type.</returns>
        public static KeyValue Attr(string key, string value) => new() { Key = key, Value = new AnyValue { StringValue = value } };

        /// <summary>
        /// Creates the <see cref="KeyValue"/> protoBuffer type from <see cref="OtelAttribute"/>.
        /// </summary>
        /// <param name="attribute">The attributes to be converted.</param>
        /// <returns>The converted attributes.</returns>
        public static KeyValue FromOtelAttribute(OtelAttribute attribute)
        {
            return Attr(attribute.Key, attribute.Value.ToString() ?? string.Empty);
        }
    }
}
