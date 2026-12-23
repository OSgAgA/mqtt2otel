using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using mqtt2otel.Helper;
using mqtt2otel.Interfaces;
using mqtt2otel.InternalLogging;
using mqtt2otel.InternalMetrics;
using mqtt2otel.Manifest;
using mqtt2otel.OtelProvider;
using mqtt2otel.Parser;
using mqtt2otel.Stores;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using System.Data;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using static OpenTelemetry.Proto.Trace.V1.Status.Types;

namespace mqtt2otel
{
    /// <summary>
    /// The main class for communicating with the open telemetry endpoint
    /// </summary>
    public class OtelCoordinator : IOtelCoordinator
    {
        /// <summary>
        /// The data stores used by the application to exchange data asynchronously.
        /// </summary>
        private IDataStores dataStores;

        /// <summary>
        /// The logger used for internal logging.
        /// </summary>
        private ILogger<OtelCoordinator> internalLogger;

        /// <summary>
        /// The meter for reporting internal metrics.
        /// </summary>
        private OtelInternalMeter otelMeter;

        /// <summary>
        /// The factory used for creating new and accessing existing meters.
        /// </summary>
        private OtelResourceFactory? otelMeterFactory = null;

        /// <summary>
        /// The parser used for parsing expressions embedded in a subscription.
        /// </summary>
        private IEmbeddedExpressionParser embeddedExpressionParser;

        /// <summary>
        /// The global application settings.
        /// </summary>
        private ApplicationSettings settings;

        /// <summary>
        /// The provider for getting date and time values.
        /// </summary>
        private IDateTimeProvider dateTimeProvider;

        /// <summary>
        /// The factory for creating open telemetry exporters.
        /// </summary>
        private IOtelExporterFactory exporterFactory;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelCoordinator"/> class.
        /// </summary>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="dataStores">The data stores used by the application to exchange data asynchronously.</param>
        /// <param name="meter">The meter for reporting internal metrics.</param>
        /// <param name="embeddedExpressionParser">The parser used for parsing expressions embedded in a subscription.</param>
        /// <param name="exporterFactory">The exporter factory.</param>
        public OtelCoordinator(ILogger<OtelCoordinator> internalLogger, IDataStores dataStores, OtelInternalMeter meter, IEmbeddedExpressionParser embeddedExpressionParser,
            ApplicationSettings settings, IDateTimeProvider dateTimeProvider, IOtelExporterFactory exporterFactory)
        {
            this.otelMeter = meter;
            this.internalLogger = internalLogger;
            this.dataStores = dataStores;
            this.dataStores.SignalStore.SignalCreator = this.CreateInstrument;
            this.embeddedExpressionParser = embeddedExpressionParser;
            this.settings = settings;
            this.dateTimeProvider = dateTimeProvider;
            this.exporterFactory = exporterFactory;
        }

        /// <summary>
        /// Connects to the server as described in the manifest and prepares all metrics and loggers.
        /// </summary>
        /// <param name="manifest">The manifest, contiaining the connection information.</param>
        public void Connect(Manifest.Manifest manifest)
        {
            foreach (var otelConnection in manifest.OtelConnections)
            {
                string name = otelConnection.Name;

                if (string.IsNullOrWhiteSpace(name)) name = "Default";

                using (this.internalLogger.StartActivity($"Otel connection information for: {otelConnection.Name}"))
                {
                    this.internalLogger.LogInformation("Otel endpoint:              {OtelEndpoint}", otelConnection.Endpoint.FullAddress.SanitizeForLog());
                    this.internalLogger.LogInformation("Otel export protocoll:      {OtelExportProtocol}", otelConnection.OtlpExportProtocol);
                    this.internalLogger.LogInformation("Otel export processor type: {OtelExportProcessorType}", otelConnection.ExportProcessorType);
                    this.internalLogger.LogInformation("Otel service name:          {OtelServiceNamespace}", otelConnection.ServiceName.SanitizeForLog());
                    this.internalLogger.LogInformation("Otel service version:       {OtelServicVersion}", otelConnection.ServiceVersion.SanitizeForLog());
                    this.internalLogger.LogInformation("Otel service namespace:     {OtelServiceNamespace}", otelConnection.ServiceNamespace.SanitizeForLog());
                }
            }

            this.otelMeter.Connections.Record(manifest.OtelConnections.Count);

            this.internalLogger.LogInformation("Initializing otel meters...");
            this.InitializeMeters(manifest);
            this.internalLogger.LogInformation("Otel meters initialization successful.");

            this.internalLogger.LogInformation("Initializing otel logging...");
            this.InitializeLogging(manifest);
            this.internalLogger.LogInformation("Otel logging initialization successful.");

            this.internalLogger.LogInformation("Initializing otel tracing...");
            this.InitializeTraces(manifest);
            this.internalLogger.LogInformation("Otel tracing initialization successful.");
        }

        /// <summary>
        /// Creates open telemetry spans from the provided list. Spans must be valid when used in this list.
        /// </summary>
        /// <param name="spans">The spans that should be created.</param>
        public async Task CreateSpans(List<OtelSpan> spans)
        {
            foreach (var span in spans)
            {
                try
                {
                    if (span.OtelConnection == null || span.StartedAsDateTime == null || span.Kind == null || span.CompletedAsDateTime == null || span.Status == null || span.Context == null)
                    {
                        this.internalLogger.LogError("Cannot create trace as one of the following properties is null: {otelConnection}, {Started}, {Kind}, {Completed}, {Status}, {Context}",
                                                       span.OtelConnection, span.StartedAsDateTime, span.Kind, span.CompletedAsDateTime, span.Status, span.Context);
                        continue;
                    }

                    var trace = this.otelMeterFactory!.GetOrCreateResource(span.OtelConnection, span.OtelScope).Trace;

                    if (span.IsRetentionExceeded(this.dateTimeProvider.GetUtcNow()))
                    {
                        switch (span.RetentionStrategy)
                        {
                            case SpanRetentionStrategy.CompleteWithCurrentStatus:
                                break;
                            case SpanRetentionStrategy.CompleteWithCurrentStatusAndEvent:
                                if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                break;
                            case SpanRetentionStrategy.CompleteOk:
                                span.Status = StatusCode.Ok;
                                break;
                            case SpanRetentionStrategy.CompleteOkWithEvent:
                                span.Status = StatusCode.Ok;
                                if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                break;
                            case SpanRetentionStrategy.CompleteUnset:
                                span.Status = StatusCode.Unset;
                                break;
                            case SpanRetentionStrategy.CompleteUnsetWithEvent:
                                span.Status = StatusCode.Unset;
                                if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                break;
                            case SpanRetentionStrategy.CompleteError:
                                span.Status = StatusCode.Error;
                                break;
                            case SpanRetentionStrategy.CompleteErrorWithEvent:
                                span.Status = StatusCode.Error;
                                if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                break;
                            case SpanRetentionStrategy.Ignore:
                                continue;
                            case SpanRetentionStrategy.ThrowError:
                                this.internalLogger.LogError("Span with id {SpanId} exceeded its retention time and is dropped.", span.Id);
                                break;
                            case null:
                                break;
                            default:
                                break;
                        }
                    }

                    await trace.AddSpan(span);
                }
                catch (Exception ex)
                {
                    this.internalLogger.LogError(ex, "Could not create span with name {SpanName}.", span.Name);
                }
            }
        }

        /// <summary>
        /// Initializes the otel meters based on the provided settings.
        /// </summary>
        /// <param name="manifest">The rules for creating meters.</param>
        private void InitializeMeters(Manifest.Manifest manifest)
        {
            this.otelMeterFactory = new OtelResourceFactory(manifest.OtelScopes, settings, this.exporterFactory);
            this.otelMeterFactory.RegisterOtelConnections(manifest.OtelConnections);

            foreach (var processor in manifest.Processors)
            {
                foreach (var metric in processor.Otel.Metrics)
                {
                    if (metric.OtelConnection == null) continue;

                    this.otelMeterFactory.GetOrCreateResource(metric.OtelConnection, metric.OtelScope);
                }
            }
        }

        /// <summary>
        /// Initializes the otel traces based on the provided settings.
        /// </summary>
        /// <param name="manifest">The rules for creating meters.</param>
        private void InitializeTraces(Manifest.Manifest manifest)
        {
            foreach (var otelConnection in manifest.OtelConnections)
            {
                var traceBuffer = new OtelTraceBuffer(maxSpans: 1_000_000);
                var resource = this.otelMeterFactory!.GetOrCreateResource(otelConnection.Name, otelScope: null);
                resource.SetTraceBuffer(traceBuffer);
            }
        }

        /// <summary>
        /// Creates and store the otel meter instrument based on the given rule and subscription.
        /// </summary>
        /// <param name="measurement">The measurement for which an instrument should be created.</param>
        /// <param name="parsingContext">The current parsing context.</param>
        /// <exception cref="ArgumentNullException">Thrown if a subscription rule is defined without a name.</exception>
        /// <exception cref="Exception">Thrown if instrument does not exist.</exception>
        private void CreateInstrument(OtelMeasurement measurement, ParsingContext parsingContext)
        {
            if (measurement.Name == null) throw new ArgumentNullException(nameof(measurement.Name));

            if (this.otelMeterFactory == null)
            {
                throw new Exception($"{nameof(CreateInstrument)} called with {nameof(this.otelMeterFactory)} not set.");
            }

            var resource = this.otelMeterFactory.GetOrCreateResource(measurement.OtelConnection, measurement.OtelScope);

            TypeHelper.CallMethodWithGenericType(this, measurement.SignalDataType, nameof(CreateMeter), new object[] { measurement, parsingContext, resource });
        }

        /// <summary>
        /// Initializes open telemetry logging based on the provided manifest.
        /// </summary>
        /// <param name="manifest">The manifest providing the logging configuration and the logging rules.</param>
        /// <exception cref="Exception">Thrown if no otel server endpoint is defined.</exception>
        private void InitializeLogging(Manifest.Manifest manifest)
        {
            foreach (var otelConnection in manifest.OtelConnections)
            {
                var loggingBuffer = new OtelLogBuffer(TypeHelper.LogLevelToSeverityNumber(otelConnection.MinimumLogLevel), maxRecords: 100_000);
                var resource = this.otelMeterFactory!.GetOrCreateResource(otelConnection.Name, otelScope: null);
                resource.SetLogBuffer(loggingBuffer);
            }

            foreach (var processor in manifest.Processors)
            {
                foreach (var otelLoggingRule in processor.Otel.Logs)
                {
                    if (otelLoggingRule.OtelConnection == null) throw new Exception($"Internal error: {nameof(otelLoggingRule.OtelConnection)} must not be null for logging rule: {otelLoggingRule.Name}");

                    var resource = this.otelMeterFactory!.GetOrCreateResource(otelLoggingRule.OtelConnection, otelScope: null);
                    this.dataStores.LoggerStore.StoreLogger(otelLoggingRule.InternalId, resource.Logging);
                }
            }
        }

        /// <summary>
        /// Creates a new meter for the value of the given type.
        /// </summary>
        /// <typeparam name="T">The type of the provided value.</typeparam>
        /// <param name="measurement">The measurement containing the value.</param>
        /// <param name="context">The parsing context.</param>
        /// <param name="resource">The resource where this meter should be added to.</param>
        private async Task CreateMeter<T>(OtelMeasurement measurement, ParsingContext context, OtelResourceBuffer resource) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);

            OtelMetricBuffer meter;

            if (measurement.Instrument == OtelMetricInstrument.Histogram && measurement.HistogramBucketBoundaries.Count > 0)
            {
                var buckets = TypeHelper.Parse<double>(measurement.HistogramBucketBoundaries).ToArray();
                meter = resource.AddMetric(new OtelMetricBuffer(measurement.Name, metric.Description, metric.Unit, measurement.Attributes, OtelMetricInstrument.Histogram, measurement.SignalDataType, buckets));
            }
            else
            {
                meter = resource.AddMetric(new OtelMetricBuffer(measurement.Name, metric.Description, metric.Unit, measurement.Attributes, measurement.Instrument, measurement.SignalDataType));
            }

            this.dataStores.SignalStore.RegisterCallback(measurement, (timestamp) => this.RecordAttributedValue<T>(measurement, async (value, attributes) => await meter.AddDatapoint(timestamp ?? DateTime.UtcNow, value, attributes.ToOtelAttributes())));
        }

        /// <summary>
        /// Record a value stored in the signal store via an instrument including all provided attributes.
        /// </summary>
        /// <typeparam name="TPayload">The type of the value stored.</typeparam>
        /// <param name="measurement">The measurement that should be recorded.</param>
        /// <param name="record">An action that will record the payload and the provided attributes to the instrument.</param>
        private void RecordAttributedValue<TPayload>(OtelMeasurement measurement, Action<TPayload, TagList> record) where TPayload : struct
        {
            var metric = this.dataStores.SignalStore.GetValue<TPayload>(measurement);

            this.internalLogger.LogDebug("Providing measurement ({Value}) with attributes ({Attributes}).", metric.Value.ToString().SanitizeForLog(), string.Join(",", metric.Attributes.Select(attribute => attribute.Key.SanitizeForLog() + ": " + attribute.Value.ToString().SanitizeForLog())));

            record(metric.Value, metric.Attributes.ToTagList());
        }

        /// <summary>
        /// Disposes the class and ensures that no signals are sent to the otel servers anymore.
        /// </summary>
        public void Dispose()
        {
            this.otelMeter.Connections.Record(0);

            if (this.otelMeterFactory != null) this.otelMeterFactory.DisposeMeters();

            this.dataStores.LoggerStore.DeleteStore();
        }
    }
}
