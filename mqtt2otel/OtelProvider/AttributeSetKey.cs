using OpenTelemetry.Proto.Common.V1;
using System.ComponentModel.DataAnnotations;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents a unique key for a set of attributes.
    /// </summary>
    public sealed class AttributeSetKey : IEquatable<AttributeSetKey>
    {
        /// <summary>
        /// The attributes forming the key.
        /// </summary>
        public KeyValue[] Attributes { get; }

        /// <summary>
        /// A hash representing the attributes. 
        /// 
        /// The hash is not fully unique and may contain collisions, as it is build by just concatenating keys and values!
        /// </summary>
        private readonly int hash;

        /// <summary>
        /// Initializes a new instance of the <see cref="AttributeSetKey"/> class.
        /// </summary>
        /// <param name="attributes">The attributes represented by this key.</param>
        public AttributeSetKey(IReadOnlyList<OtelAttribute> attributes)
        {
            var items = new KeyValue[attributes.Count];
            for (int i = 0; i < items.Length; i++)
                items[i] = new() { Key = attributes[i].Key, Value = new AnyValue { StringValue = Normalize(attributes[i].Value).ToString() } };

            Array.Sort(items, static (a, b) => string.CompareOrdinal(a.Key, b.Key));
            Attributes = items;

            var h = new HashCode();
            foreach (var kv in items)
            {
                h.Add(kv.Key, StringComparer.Ordinal);
                h.Add(kv.Value);
            }
            hash = h.ToHashCode();
        }

        /// <summary>
        /// Normalize so int 1 and long 1 are the same, and the value maps cleanly to OTLP AnyValue
        /// </summary>
        /// <param name="value">The value to be normalized.</param>
        /// <returns>The normalized value.</returns>
        private static object Normalize(object? value) => value switch
        {
            null => "",
            string or bool => value,
            sbyte or byte or short or ushort or int or uint or long => Convert.ToInt64(value),
            float or double or decimal => Convert.ToDouble(value),
            _ => value.ToString() ?? ""
        };

        /// <summary>
        /// Tests whether two instances are equal.
        /// </summary>
        /// <param name="other">The other instance to compare to.</param>
        /// <returns>True, if equal.</returns>
        public bool Equals(AttributeSetKey? other)
        {
            if (other is null || other.hash != hash || other.Attributes.Length != Attributes.Length) return false;

            // As hash is not unique, double check the attributes.
            for (int i = 0; i < Attributes.Length; i++)
            {
                if (!string.Equals(Attributes[i].Key, other.Attributes[i].Key, StringComparison.Ordinal) ||
                    !Attributes[i].Value.Equals(other.Attributes[i].Value))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Tests whether two instances are equal.
        /// </summary>
        /// <param name="obj">The other instance to compare to.</param>
        /// <returns>True, if equal.</returns>
        public override bool Equals(object? obj) => Equals(obj as AttributeSetKey);

        /// <summary>
        /// Gets the hash code of the instance.
        /// </summary>
        /// <returns>The hash code.</returns>
        public override int GetHashCode() => hash;
    }
}
