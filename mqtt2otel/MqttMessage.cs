using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace mqtt2otel
{
    /// <summary>
    /// Represents a received mqtt message.
    /// </summary>
    /// <param name="timestamp">The message timestamp.</param>
    /// <param name="subscriptionId">The id used when subscribing to the broker.</param>
    /// <param name="topic">The topic from which the message was send.</param>
    /// <param name="payload">The message payload.</param>
    /// <param name="userProperties">The message user properties if available.</param>
    /// <param name="responseTopic">The message response topic if available.</param>
    /// <param name="correlationData">The correlation data for the response topic.</param>
    public class MqttMessage(DateTime timestamp, uint subscriptionId = 0, string topic = "", string payload = "", List<UserProperty>? userProperties = null, string? responseTopic = null, string? correlationData = null)
    {
        /// <summary>
        /// Gets or sets the timestamp associated with the message. Timestamp is either provided with the message itself,
        /// e.g. via a user property, or is utc now.
        /// </summary>
        public DateTime Timestamp { get; set; } = timestamp;

        /// <summary>
        /// Gets or sets the message payload.
        /// </summary>
        public string Payload { get; set; } = payload;

        /// <summary>
        /// Gets or sets the id of the mqtt broker subscription, that triggered the message delivery.
        /// </summary>
        public uint SubscriptionId { get; set; } = subscriptionId;

        /// <summary>
        /// Gets or sets the message topic.
        /// </summary>
        public string Topic { get; set; } = topic;

        /// <summary>
        /// Gets or sets the user properties associated with this message.
        /// </summary>
        public List<UserProperty> UserProperties { get; set; } = userProperties ?? new List<UserProperty>();

        /// <summary>
        /// Gets or sets the response topic if available.
        /// </summary>
        public string? ResponseTopic { get; set; } = responseTopic;

        /// <summary>
        /// Gets or sets the correlation data if available. Usually used with a response topic.
        /// </summary>
        public string? CorrelationData { get; set; } = correlationData;

        /// <summary>
        /// Provides a string representation of the message.
        /// </summary>
        /// <returns>The string reprentation of the message.</returns>
        public override string ToString()
        {
            StringBuilder sb = new();

            sb.Append("Topic: '");
            sb.Append(this.Topic);
            sb.Append("', Payload: '");
            sb.Append(this.Payload);
            sb.Append("'");

            if (this.UserProperties.Count > 0)
            {
                sb.Append("', User properties: ");
                int count = 0;
                foreach (var property in UserProperties)
                {
                    if (count++ != 0) sb.Append(", ");
                    sb.Append("'");
                    sb.Append(property.Name);
                    sb.Append("': '");
                    sb.Append(property.Value);
                    sb.Append("'");
                }
            }

            return sb.ToString();
        }
    }
}
