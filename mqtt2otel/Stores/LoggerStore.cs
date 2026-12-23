using Microsoft.Extensions.Logging;
using mqtt2otel.Manifest;
using mqtt2otel.Helper;
using mqtt2otel.Parser;
using System;
using System.Collections.Generic;
using System.Text;
using mqtt2otel.Interfaces;
using mqtt2otel.OtelProvider;

namespace mqtt2otel.Stores
{
    /// <summary>
    /// A class that stores open telemetry logger and make them accessable to consumers.
    /// </summary>
    public class LoggerStore : ILoggerStore
    {
        /// <summary>
        /// Contains the stored open telemetry loggers and their id.
        /// </summary>
        private Dictionary<Guid, OtelLogger> store = new();

        /// <summary>
        /// A payload parser that will be given to the stored <see cref="OtelLogger"/> to parse payloads.
        /// </summary>
        private readonly IPayloadParser payloadParser;

        /// <summary>
        /// A payload parser that will be given to the stored <see cref="OtelLogger"/> to parse payloads.
        /// </summary>
        private readonly IPayloadTransformation payloadTransformation;

        /// <summary>
        /// The parser for parsing texts containing embedded expressions.
        /// </summary>
        private IEmbeddedExpressionParser embeddedExpressionParser;

        /// <summary>
        /// The logger used for internal logging.
        /// </summary>
        private readonly ILogger internalLogger;

        /// <summary>
        /// Initializes a new instance of the <see cref="LoggerStore"/> class.
        /// </summary>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="payloadParser">A payload parser that will be provided to all stored loggers.</param>
        /// <param name="payloadTransformation">The payload transformation parser.</param>
        /// <param name="embeddedExpressionParser">The parser for parsing texts containing embedded expressions.</param>
        public LoggerStore(ILogger<string> internalLogger, IPayloadParser payloadParser, IPayloadTransformation payloadTransformation, IEmbeddedExpressionParser embeddedExpressionParser)
        {
            this.payloadParser = payloadParser;
            this.payloadTransformation = payloadTransformation;
            this.internalLogger = internalLogger;
            this.embeddedExpressionParser = embeddedExpressionParser;
        }

        /// <summary>
        /// Stores a logger inside the store.
        /// </summary>
        /// <param name="key">The key that identifies the logger for furhter access.</param>
        /// <param name="logBuffer">The log buffer used to export the log records.</param>
        /// <exception cref="Mqtt2OtelException">Thrown if the key allready exists.</exception>
        public void StoreLogger(Guid key, OtelLogBuffer logBuffer)
        {
            if (this.store.ContainsKey(key))
                throw new Mqtt2OtelException($"Cannot add logger with key {key} to store, as the key allready exists.");

            this.store[key] = new OtelLogger(this.internalLogger, logBuffer, payloadParser, payloadTransformation, embeddedExpressionParser);
        }

        /// <summary>
        /// Gets the logger with the given key. Throws an exception if the key was not found.
        /// Please use <see cref="ContainsKey(Guid)"/> to check for existance.
        /// </summary>
        /// <param name="key">The key under which the logger has been stored.</param>
        /// <returns>The logger with the given key.</returns>
        public OtelLogger GetLogger(Guid key)
        {
            return this.store[key];
        }

        /// <summary>
        /// Checks if a key exists in the store.
        /// </summary>
        /// <param name="key">The key to be checked.</param>
        /// <returns>A value indicating whether the key exists in the store, or not.</returns>
        public bool ContainsKey(Guid key)
        {
            return this.store.ContainsKey(key);
        }

        /// <summary>
        /// Deletes all entries from the store.
        /// </summary>
        public void DeleteStore()
        {
            this.store.Clear();
        }
    }
}
