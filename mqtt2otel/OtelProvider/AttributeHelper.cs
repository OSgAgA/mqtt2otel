using OpenTelemetry.Proto.Common.V1;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace mqtt2otel.OtelProvider
{
    public static class AttributeProtoHelper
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

        /// <summary>
        /// Creates the <see cref="KeyValue"/> protoBuffer type from <see cref="OtelAttribute"/>.
        /// </summary>
        /// <param name="attributes">The attributes to be converted.</param>
        /// <returns>The converted attributes.</returns>
        public static List<KeyValue> FromOtelAttributes(IEnumerable<OtelAttribute> attributes)
        {
            var result = new List<KeyValue>();

            foreach (var attribute in attributes)
            {
                result.Add(FromOtelAttribute(attribute));
            }

            return result;
        }

        /// <summary>
        /// Creates a list of <see cref="KeyValuePair"/>s from proto buffer attributes.
        /// </summary>
        /// <param name="attributes">The proto buffer attributes to be converted.</param>
        /// <returns>The created attributes.</returns>
        public static List<KeyValuePair<string, object?>> ToKeyValuePairs(IEnumerable<KeyValue> attributes)
        {
            var result = new List<KeyValuePair<string, object?>>();

            foreach (var attribute in attributes)
            {
                if (attribute.Value.HasIntValue) result.Add(new KeyValuePair<string, object?>(attribute.Key, attribute.Value.IntValue));
                if (attribute.Value.HasDoubleValue) result.Add(new KeyValuePair<string, object?>(attribute.Key, attribute.Value.DoubleValue));
                if (attribute.Value.HasBoolValue) result.Add(new KeyValuePair<string, object?>(attribute.Key, attribute.Value.BoolValue));
                if (attribute.Value.HasStringValue) result.Add(new KeyValuePair<string, object?>(attribute.Key, attribute.Value.StringValue));
            }

            return result;
        }

        /// <summary>
        /// Creates a list of <see cref="OtelAttribute"/>s from proto buffer attributes.
        /// </summary>
        /// <param name="attributes">The proto buffer attributes to be converted.</param>
        /// <returns>The created attributes.</returns>
        public static List<OtelAttribute> ToOtelAttributes(IEnumerable<KeyValue> attributes)
        {
            var result = new List<OtelAttribute>();

            foreach (var attribute in attributes)
            {
                if (attribute.Value.HasIntValue) result.Add(new OtelAttribute(attribute.Key, attribute.Value.IntValue));
                if (attribute.Value.HasDoubleValue) result.Add(new OtelAttribute(attribute.Key, attribute.Value.DoubleValue));
                if (attribute.Value.HasBoolValue) result.Add(new OtelAttribute(attribute.Key, attribute.Value.BoolValue));
                if (attribute.Value.HasStringValue) result.Add(new OtelAttribute(attribute.Key, attribute.Value.StringValue));
            }

            return result;
        }
    }
}
