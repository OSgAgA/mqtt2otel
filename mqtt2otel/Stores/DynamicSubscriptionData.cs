using mqtt2otel.Interfaces;
using mqtt2otel.Manifest;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace mqtt2otel.Stores
{
    /// <summary>
    /// Represents a subscription to a mqtt broker and connects it with the associated 
    /// mqtt2otel subscriptions and processors.
    /// </summary>
    /// <param name="subscription">The internal subscription associated with the mqtt subscription.</param>
    /// <param name="processor">The processor associated with the mqtt subscription.</param>
    /// <param name="timeoutInSeconds">Timeout in seconds</param>
    public class DynamicSubscriptionData(string topic, DateTime creationTime, MqttSubscription? subscription = null, Processor? processor = null, int timeoutInSeconds = 2)
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="DynamicSubscriptionData"/> class.
        /// 
        /// Empty constructor for serializiation.
        /// </summary>
        public DynamicSubscriptionData() : this("", DateTime.UtcNow)
        {

        }

        /// <summary>
        /// Gets or sets the topic of the subscription.
        /// </summary>
        public string Topic { get; set; } = topic;

        /// <summary>
        /// Gets the internal subscription associated with the mqtt subscription.
        /// </summary>
        public MqttSubscription? Subscription { get; set; } = subscription;

        /// <summary>
        /// Gets or sets the received messages, that are not yet processed.
        /// </summary>
        public List<MqttMessage> MessageBuffer { get; set; } = new List<MqttMessage>();

        /// <summary>
        /// Gets the processor associated with the mqtt subscription.
        /// </summary>
        public Processor? Processor { get; set; } = processor;

        /// <summary>
        /// Gets or sets the timeout after which the object will be discarded.
        /// </summary>
        public int TimeoutInSeconds { get; set; } = timeoutInSeconds;

        /// <summary>
        /// The date and time, when this object was created.
        /// </summary>
        public DateTime Created = creationTime;

        /// <summary>
        /// Gets or sets the subscription id, which is used for unsubscribing. If set to null, this is not subscribed
        /// to yet.
        /// </summary>
        public uint? SubscriptionId { get; set; } = null;

        /// <summary>
        /// Gets or sets the name of the otel connection used while subscribing.
        /// </summary>
        public string? ConnectionName { get; set; } = null;

        /// <summary>
        /// The subscription is active when neither the max count is reached nor the timeout has been exceeded.
        /// </summary>
        /// <param name="utcNow">The current date and time.</param>
        /// <returns>A value indicating, whether this object can be deleted.</returns>
        public bool CanBeDeleted(DateTime utcNow)
        {
            return (utcNow - this.Created).TotalSeconds >= TimeoutInSeconds;
        }
    }
}
