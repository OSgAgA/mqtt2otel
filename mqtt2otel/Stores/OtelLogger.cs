using Microsoft.Extensions.Logging;
using mqtt2otel.Helper;
using mqtt2otel.Interfaces;
using mqtt2otel.InternalLogging;
using mqtt2otel.Manifest;
using mqtt2otel.OtelProvider;
using mqtt2otel.Parser;
using mqtt2otel.Transformation;
using Newtonsoft.Json.Linq;
using OpenTelemetry.Proto.Logs.V1;
using OpenTelemetry.Proto.Trace.V1;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Stores
{
    /// <summary>
    /// Represents a logger for logging mqtt payloads to an open telemetry endpoint.
    /// </summary>
    public class OtelLogger
    {
        /// <summary>
        /// The timestamp identifier for log entries.
        /// </summary>
        private const string logTimestampKey = "otel_timestamp";

        /// <summary>
        /// A payload parser for parsing mqtt payloads.
        /// </summary>
        private readonly IPayloadParser payloadParser;

        /// <summary>
        /// A transformation parser for applying transformation to payloads.
        /// </summary>
        private readonly IPayloadTransformation payloadTransformation;

        /// <summary>
        /// The logger used for internal logging.
        /// </summary>
        private readonly ILogger internalLogger;

        /// <summary>
        /// The parser for parsing texts containing embedded expressions.
        /// </summary>
        public IEmbeddedExpressionParser embeddedExpressionParser;

        /// <summary>
        /// The log buffer for sending logs to an otel endpoint.
        /// </summary>
        private readonly OtelLogBuffer logBuffer;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelLogger"/> class.
        /// </summary>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="logBuffer">The log buffer for sending logs to an otel endpoint.</param>
        /// <param name="payloadParser">The payload parser used for parsing mqtt payloads.</param>
        /// <param name="payloadTransformation">The payload transformation parser used for transforming mqtt payloads.</param>
        /// <param name="embeddedExpressionParser">The parser for parsing texts containing embedded expressions.</param>
        public OtelLogger(ILogger internalLogger, OtelLogBuffer logBuffer, IPayloadParser payloadParser, IPayloadTransformation payloadTransformation, IEmbeddedExpressionParser embeddedExpressionParser)
        {
            this.logBuffer = logBuffer;
            this.payloadParser = payloadParser;
            this.payloadTransformation = payloadTransformation;
            this.internalLogger = internalLogger;
            this.embeddedExpressionParser = embeddedExpressionParser;
        }

        /// <summary>
        /// Processes a log message given as a string payload.
        /// </summary>
        /// <param name="message">The message received from the broker.</param>
        /// <param name="rule">The log rule that define how to interpret the payload.</param>
        /// <param name="variables">Variables that can be applied to the payload.</param>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="combinedAttributes">All attributes that should be applied to the log message.</param>
        /// <param name="spanContext">The span context for the log message if available.</param>
        public async Task ProcessLogMessage(MqttMessage message, OtelLoggingRule rule, IEnumerable<Variable> variables, ILogger internalLogger, IEnumerable<OtelAttribute> combinedAttributes, OtelSpanContext? spanContext = null)
        {
            if (rule.Name == null) throw new Exception($"Internal error: rule name must not be null.");

            if (!string.IsNullOrWhiteSpace(rule.Transform))
            {
                using (this.internalLogger.StartActivity("Logger rule transformation"))
                {
                    message.Payload = this.payloadTransformation.Apply(rule.Transform, new ParsingContext(variables, message));
                }
            }

            var context = new ParsingContext(variables, message);
            List<KeyValuePair<string, object?>> attributes = combinedAttributes
                .Select(attribute => new KeyValuePair<string, object?>(
                    this.embeddedExpressionParser.Expand(attribute.Key, context),
                    this.embeddedExpressionParser.Expand(attribute.Value.ToString() ?? string.Empty, context)))
                .ToList();

            DateTime timestamp = DateTime.UtcNow;
            string? body = string.Empty;
            using (this.internalLogger.StartActivity("Logger rule execution"))
            {
                switch (rule.PayloadType)
                {
                    case OtelLoggingPayloadType.Text:
                        body = message.Payload;
                        break;
                    case OtelLoggingPayloadType.Json:
                        Dictionary<string, object?>? obj = null;
                        obj = Newtonsoft.Json.Linq.JObject.Parse(message.Payload).ToObject<Dictionary<string, object?>>();

                        if (obj == null) throw new Exception($"{rule.Name}: Cannot parse message payload as json.");

                        string messageKey = rule.MessageKey;
                        if (obj.ContainsKey(messageKey))
                        {
                            body = obj[messageKey]?.ToString();
                            obj.Remove(messageKey);
                            var additionalAttributes = obj.Select(kvp => new KeyValuePair<string, object?>(kvp.Key, kvp.Value)).ToList();
                            attributes.AddRange(additionalAttributes);

                            var query = attributes.Where(attr => attr.Key == logTimestampKey);

                            if (query.Any())
                            {
                                var value = query.First().Value;

                                if (value != null)
                                {
                                    if (value.GetType() == typeof(DateTime))
                                    {
                                        timestamp = (DateTime)value;
                                    }
                                    else if (DateTimeHelper.TryParseToUtc(value.ToString() ?? string.Empty, out var ts))
                                    {
                                        timestamp = ts;
                                    }
                                }
                            }
                            else
                            {
                                DateTime? timestampFromRule = null;

                                if (!string.IsNullOrWhiteSpace(rule.Timestamp))
                                {
                                    var timestampAsString = this.payloadParser.Parse<string>(rule.Timestamp, context);
                                    if (DateTimeHelper.TryParseToUtc(timestampAsString, out var tmp))
                                    {
                                        timestampFromRule = tmp;
                                    }
                                }

                                if (timestampFromRule != null)
                                {
                                    timestamp = timestampFromRule.Value;
                                }
                                else
                                {
                                    timestamp = message.Timestamp;
                                }
                            }
                        }
                        else
                        {
                            body = obj.ToString();
                        }

                        break;
                    default:
                        throw new Exception($"Internal error. Unknown payload type: {rule.PayloadType.ToString()}.");
                }
            }

            using (this.internalLogger.StartActivity("Log to otel"))
            {
                await ApplyLoglevelAndLogToOtel(internalLogger, attributes, body, timestamp, rule, spanContext);
            }
        }

        /// <summary>
        /// Applies a log level (if provided) and logs the message to open telemetry server.
        /// </summary>
        /// <param name="internalLogger">The logger for internal logging.</param>
        /// <param name="attributes">The log attributes that should be added as a log scope.</param>
        /// <param name="body">The log message body.</param>
        /// <param name="rule">The rule that should be applied for logging.</param>
        /// <param name="spanContext">The span context if available.</param>
        private async Task ApplyLoglevelAndLogToOtel(ILogger internalLogger, List<KeyValuePair<string, object?>> attributes, string? body, DateTime timestamp, OtelLoggingRule rule, OtelSpanContext? spanContext)
        {
            string loglevelKey = rule.LogLevelKey;
            SeverityNumber logLevel = SeverityNumber.Info;

            if (body == null) return;
            var attributesDict = attributes.ToDictionary();
            if (attributesDict.ContainsKey(loglevelKey))
            {
                if (attributesDict[loglevelKey] is string loglevelString && loglevelString != null)
                {
                    if (TypeHelper.TryParseLogLevel(loglevelString, out var level))
                    {
                        logLevel = level;
                    }
                    else
                    {
                        internalLogger.LogError("Could not parse {LogLevelKey}: '{LogLevelString}' as log level.", loglevelKey.SanitizeForLog(), loglevelString.SanitizeForLog());
                    }
                }
                else
                {
                    var obj = attributesDict[loglevelKey]?.ToString();
                    internalLogger.LogError("Could not parse {LogLevelKey}: '{Object}' of type {TypeName} as log level.", loglevelKey.SanitizeForLog(), obj, obj?.GetType().FullName);
                }
            }

            if (spanContext != null)
            {
                if (!TraceHelper.TryTraceIdToBytes(spanContext.TraceIdAsBytes, out var traceId)) throw new ArgumentException($"Invalid trace id: {spanContext.TraceId}");
                if (!TraceHelper.TrySpanIdToBytes(spanContext.SpanIdAsBytes, out var spanId)) throw new ArgumentException($"Invalid span id: {spanContext.SpanId}");

                await this.logBuffer.AddLogRecord(new OtelLogRecord(timestamp, timestamp, logLevel, logLevel.ToString(), body, attributes.ToOtelAttributes(), traceId, spanId));
            } else
            {
                await this.logBuffer.AddLogRecord(new OtelLogRecord(timestamp, timestamp, logLevel, logLevel.ToString(), body, attributes.ToOtelAttributes()));
            }
        }
    }
}
