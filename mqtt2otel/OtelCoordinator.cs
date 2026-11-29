using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using mqtt2otel.Helper;
using mqtt2otel.Interfaces;
using mqtt2otel.InternalLogging;
using mqtt2otel.InternalMetrics;
using mqtt2otel.Manifest;
using mqtt2otel.Parser;
using mqtt2otel.Shared.Helper;
using mqtt2otel.Stores;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using System.Data;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace mqtt2otel
{
    /// <summary>
    /// The main class for communicating with the open telemetry endpoint
    /// </summary>
    public class OtelCoordinator : IOtelCoordinator
    {
        /// <summary>
        /// Gets the logger factory map, that maps the otel connection name to the loggerFactory used for creating otel loggers.
        /// </summary>
        private Dictionary<string, ILoggerFactory> loggerFactoryMap = new();

        /// <summary>
        /// The data stores used by the application to exchange data asynchronously.
        /// </summary>
        private IDataStores dataStores;

        /// <summary>
        /// Ensures that the meter providers will not get garbage collected.
        /// </summary>
        private List<MeterProvider> meterProviders { get; set; } = new();

        /// <summary>
        /// Ensures that the tracer providers will not get garbage collected.
        /// </summary>
        private List<TracerProvider> tracerProviders { get; set; } = new();

        /// <summary>
        /// Maps a connection name to an activity source.
        /// </summary>
        private Dictionary<string, ActivitySource> activitySources { get; set; } = new();

        /// <summary>
        /// The logger used for internal logging.
        /// </summary>
        private ILogger<OtelCoordinator> internalLogger;

        /// <summary>
        /// The exporter builder for creating open telemetry exporters.
        /// </summary>
        private IOtelExporterBuilder exporterBuilder;

        /// <summary>
        /// The meter for reporting internal metrics.
        /// </summary>
        private OtelInternalMeter otelMeter;

        /// <summary>
        /// The factory used for creating new and accessing existing meters.
        /// </summary>
        private OtelMeterFactory? otelMeterFactory = null;

        /// <summary>
        /// The parser used for parsing expressions embedded in a subscription.
        /// </summary>
        private IEmbeddedExpressionParser embeddedExpressionParser;

        /// <summary>
        /// The global application settings.
        /// </summary>
        private ApplicationSettings settings;

        /// <summary>
        /// The open telemetry collector helper.
        /// </summary>
        private OtelCollector collector;

        /// <summary>
        /// The provider for getting date and time values.
        /// </summary>
        private IDateTimeProvider dateTimeProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelCoordinator"/> class.
        /// </summary>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="exporterBuilder">The exporter builder for creating open telemetry exporters.</param>
        /// <param name="dataStores">The data stores used by the application to exchange data asynchronously.</param>
        /// <param name="meter">The meter for reporting internal metrics.</param>
        /// <param name="embeddedExpressionParser">The parser used for parsing expressions embedded in a subscription.</param>
        /// <param name="collector">The open telemetry collector helper.</param>
        public OtelCoordinator(ILogger<OtelCoordinator> internalLogger, IOtelExporterBuilder exporterBuilder, IDataStores dataStores, OtelInternalMeter meter, IEmbeddedExpressionParser embeddedExpressionParser,
            ApplicationSettings settings, OtelCollector collector, IDateTimeProvider dateTimeProvider)
        {
            this.otelMeter = meter;
            this.internalLogger = internalLogger;
            this.exporterBuilder = exporterBuilder;
            this.dataStores = dataStores;
            this.dataStores.SignalStore.SignalCreator = this.CreateInstrument;
            this.embeddedExpressionParser = embeddedExpressionParser;
            this.settings = settings;
            this.collector = collector;
            this.dateTimeProvider = dateTimeProvider;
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
            this.collector.CreateConfig(manifest.OtelConnections);
            this.InitializeTraces(manifest);
            this.internalLogger.LogInformation("Otel tracing initialization successful.");
        }

        /// <summary>
        /// Creates open telemetry spans from the provided list. Spans must be valid when used in this list.
        /// </summary>
        /// <param name="spans">The spans that should be created.</param>
        public void CreateSpans(List<OtelSpan> spans)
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

                    if (this.activitySources.TryGetValue(span.OtelConnection, out var source))
                    {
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
                                    span.Status = ActivityStatusCode.Ok;
                                    break;
                                case SpanRetentionStrategy.CompleteOkWithEvent:
                                    span.Status = ActivityStatusCode.Ok;
                                    if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                    break;
                                case SpanRetentionStrategy.CompleteUnset:
                                    span.Status = ActivityStatusCode.Unset;
                                    break;
                                case SpanRetentionStrategy.CompleteUnsetWithEvent:
                                    span.Status = ActivityStatusCode.Unset;
                                    if (span.RetentionExceededEvent != null) span.Events.Add(span.RetentionExceededEvent);
                                    break;
                                case SpanRetentionStrategy.CompleteError:
                                    span.Status = ActivityStatusCode.Error;
                                    break;
                                case SpanRetentionStrategy.CompleteErrorWithEvent:
                                    span.Status = ActivityStatusCode.Error;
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

                        List<ActivityLink> links = new List<ActivityLink>();
                        foreach (var link in span.LinkTo)
                        {
                            if (link.Context != null)
                            {
                                links.Add(new ActivityLink(link.Context.ToActivityContext(), link.Attributes.ToActivityTagsCollection()));
                            }
                            else
                            {
                                this.internalLogger.LogError("Internal error: Span link was provided without a context. Skipping link creation.");
                            }
                        }

                        span.Attributes.AddInternalAttribute(InternalAttributes.TraceId, span.Context.TraceId);
                        span.Attributes.AddInternalAttribute(InternalAttributes.SpanId, span.Context.SpanId);

                        var test = span.Attributes.ToKeyValuePairs();

                        var previous = Activity.Current;
                        Activity.Current = null;
                        using var activity = source.StartActivity( name: span.Name, kind: span.Kind.Value, tags: span.Attributes.ToKeyValuePairs(), links: links, startTime: span.StartedAsDateTime.Value);
                        Activity.Current = previous;

                        if (activity == null)
                        {
                            this.internalLogger.LogError("Could not create activity for trace. StartActivitity returned null.");
                            continue;
                        }

                        activity.ActivityTraceFlags = ActivityTraceFlags.None;

                        if (span.ParentContext != null)
                        {
                            activity.SetParentId(span.ParentContext.Value.TraceId, span.ParentContext.Value.SpanId);
                        }
                        
                        activity.SetStatus(span.Status.Value);

                        foreach (var evt in span.Events)
                        {
                            activity.AddEvent(new ActivityEvent(evt.Name, evt.TimestampAsDateTime ?? DateTime.UtcNow, evt.Attributes.ToActivityTagsCollection()));
                        }

                        activity.SetEndTime(span.CompletedAsDateTime.Value);
                        activity.ActivityTraceFlags = ActivityTraceFlags.Recorded;

                    }
                }
                catch (Exception ex)
                {
                    this.internalLogger.LogError(ex, "Could not create span with name {SpanName}.", span.Name);
                }
            }
        }

        /// <summary>
        /// Forces a flush for all meter providers.
        /// </summary>
        public void FlushMeters()
        {
            foreach (var meterProvider in this.meterProviders)
            {
                meterProvider.ForceFlush();
            }
        }

        /// <summary>
        /// Initializes the otel meters based on the provided settings.
        /// </summary>
        /// <param name="manifest">The rules for creating meters.</param>
        private void InitializeMeters(Manifest.Manifest manifest)
        {
            this.otelMeterFactory = new OtelMeterFactory(manifest.OtelScopes, settings);

            foreach (var processor in manifest.Processors)
            {
                foreach (var metric in processor.Otel.Metrics)
                {
                    this.otelMeterFactory.GetOrCreateMeter(metric.OtelConnection, metric.OtelScope);
                }
            }

            // Create meter providers and add metrics
            foreach (var otelConnection in manifest.OtelConnections)
            {
                var resourceAttributes = new List<KeyValuePair<string, object>>()
                {
                    new KeyValuePair<string, object>(InternalAttributes.ExporterRoutingId, otelConnection.Slug)
                };

                var builder = Sdk.CreateMeterProviderBuilder()
                    .SetResourceBuilder(
                            ResourceBuilder.CreateDefault()
                            .AddService(otelConnection.ServiceName, serviceNamespace: otelConnection.ServiceNamespace, serviceVersion: otelConnection.ServiceVersion)
                            .AddAttributes(resourceAttributes));

                foreach (var meterName in this.otelMeterFactory.GetMeterNamesForConnection(otelConnection.Name))
                {
                    builder.AddMeter(meterName);
                }

                var connection = new OtelServerConnection()
                {
                    Endpoint = new OtelServerEndpoint()
                    {
                        Address = "http://localhost:4317"
                    },
                    OtlpExportProtocol = OtlpExportProtocol.Grpc,
                    ExportProcessorType = ExportProcessorType.Simple
                };

                this.exporterBuilder.AddToMeterProviderBuilder(builder, connection);

                var provider = builder.Build();

                this.meterProviders.Add(provider);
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
                var resourceAttributes = new List<KeyValuePair<string, object>>()
                {
                    new KeyValuePair<string, object>(InternalAttributes.ExporterRoutingId, otelConnection.Slug)
                };

                var builder = Sdk.CreateTracerProviderBuilder()
                    .SetResourceBuilder(
                            ResourceBuilder.CreateDefault()
                            .AddService(otelConnection.ServiceName, serviceNamespace: otelConnection.ServiceNamespace, serviceVersion: otelConnection.ServiceVersion)
                            .AddAttributes(resourceAttributes));

                var connection = new OtelServerConnection()
                {
                    Endpoint = new OtelServerEndpoint()
                    {
                        Address = "http://localhost:4317"
                    },
                    OtlpExportProtocol = OtlpExportProtocol.Grpc,
                    ExportProcessorType = ExportProcessorType.Simple
                };

                this.exporterBuilder.AddToTracerProviderBuilder(builder, connection);

                var source = new ActivitySource($"mqtt2otel.{otelConnection.Slug}");
                builder.SetSampler(new AlwaysOnSampler()); // Needed otherwise root spans are dropped.
                builder.AddSource(source.Name);
                this.activitySources[otelConnection.Name] = source;

                var provider = builder.Build();

                this.tracerProviders.Add(provider);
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
            if (measurement.SignalName == null) throw new ArgumentNullException(nameof(measurement.SignalName));

            if (this.otelMeterFactory == null)
            {
                throw new Exception($"{nameof(CreateInstrument)} called with {nameof(this.otelMeterFactory)} not set.");
            }

            var meter = this.otelMeterFactory.GetOrCreateMeter(measurement.OtelConnection, measurement.OtelScope);

            string instrumentCreationMethodName = string.Empty;

            switch (measurement.Instrument)
            {
                case OtelMetricInstrument.Gauge:
                    instrumentCreationMethodName = nameof(CreateGauge);
                    break;
                case OtelMetricInstrument.AsynchronousGauge:
                    instrumentCreationMethodName = nameof(CreateAsynchronousGauge);
                    break;
                case OtelMetricInstrument.Counter:
                    instrumentCreationMethodName = nameof(CreateCounter);
                    break;
                case OtelMetricInstrument.AsynchronousCounter:
                    instrumentCreationMethodName = nameof(CreateAsynchronousCounter);
                    break;
                case OtelMetricInstrument.UpDownCounter:
                    instrumentCreationMethodName = nameof(CreateUpDownCounter);
                    break;
                case OtelMetricInstrument.AsynchronousUpDownCounter:
                    instrumentCreationMethodName = nameof(CreateAsynchronousUpDownCounter);
                    break;
                case OtelMetricInstrument.Histogram:
                    instrumentCreationMethodName = nameof(CreateHistogram);
                    break;
                default:
                    throw new Exception($"Unsupported otel metric type: '{measurement.Instrument.ToString()}' for metric {measurement.SignalName}.");
            }

            TypeHelper.CallMethodWithGenericType(this, measurement.SignalDataType, instrumentCreationMethodName, new object[] { measurement, parsingContext, meter });
        }

        /// <summary>
        /// Initializes open telemetry logging based on the provided manifest.
        /// </summary>
        /// <param name="manifest">The manifest providing the logging configuration and the logging rules.</param>
        /// <exception cref="Exception">Thrown if no otel server endpoint is defined.</exception>
        private void InitializeLogging(Manifest.Manifest manifest)
        {
            // Create log factories for each connection
            foreach (var otelConnection in manifest.OtelConnections)
            {
                var resourceAttributes = new List<KeyValuePair<string, object>>()
                {
                    new KeyValuePair<string, object>(InternalAttributes.ExporterRoutingId, otelConnection.Slug)
                };

                this.loggerFactoryMap[otelConnection.Name] = Microsoft.Extensions.Logging.LoggerFactory.Create(builder =>
                {
                    builder.SetMinimumLevel(otelConnection.MinimumLogLevel);
                    builder.AddOpenTelemetry(options =>
                    {
                        options.SetResourceBuilder(
                            ResourceBuilder.CreateDefault()
                            .AddService(otelConnection.ServiceName, serviceNamespace: otelConnection.ServiceNamespace, serviceVersion: otelConnection.ServiceVersion)
                            .AddAttributes(resourceAttributes))
                            .IncludeScopes = true;
                        options.AddProcessor(new TimestampOverrideProcessor(this.otelMeter));

                        var connection = new OtelServerConnection()
                        {
                            Endpoint = new OtelServerEndpoint()
                            {
                                Address = "http://localhost:4317"
                            },
                            OtlpExportProtocol = OtlpExportProtocol.Grpc,
                            ExportProcessorType = ExportProcessorType.Simple
                        };

                        this.exporterBuilder.AddToLoggerOptions(options, connection);
                    });
                });
            }

            // Prrocess logging rules
            foreach (var processor in manifest.Processors)
            {
                foreach (var otelLoggingRule in processor.Otel.Logs)
                {
                    if (otelLoggingRule.OtelConnection == null) throw new Exception($"Internal error: {nameof(otelLoggingRule.OtelConnection)} must not be null for logging rule: {otelLoggingRule.Name}");

                    var logger = this.loggerFactoryMap[otelLoggingRule.OtelConnection].CreateLogger(otelLoggingRule.CategoryName);
                    this.dataStores.LoggerStore.StoreLogger(otelLoggingRule.InternalId, logger);
                }
            }
        }

        /// <summary>
        /// Creates an asynchronous gauge instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateAsynchronousGauge<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                                default(T),
                                this.embeddedExpressionParser.Expand(measurement.Description, context),
                                this.embeddedExpressionParser.Expand(measurement.Unit, context),
                                new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);

            meter.CreateObservableGauge<T>(
                measurement.SignalName,
                () => this.CreateMeasurement<T>(measurement),
                metric.Unit,
                metric.Description);
        }

        /// <summary>
        /// Creates a synchronous gauge instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateGauge<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);

            var gauge = meter.CreateGauge<T>(measurement.SignalName, metric.Unit, metric.Description);
            this.dataStores.SignalStore.RegisterCallback(measurement, () => this.RecordAttributedValue<T>(measurement, (value, attributes) => gauge.Record(value, attributes)));
        }

        /// <summary>
        /// Creates an asynchronous counter instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateAsynchronousCounter<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);
            meter.CreateObservableCounter<T>(
                measurement.SignalName,
                () => this.CreateMeasurement<T>(measurement),
                metric.Unit,
                metric.Description);
        }

        /// <summary>
        /// Creates an synchronous counter instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateCounter<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);
            var counter = meter.CreateCounter<T>(measurement.SignalName, metric.Unit, metric.Description);
            this.dataStores.SignalStore.RegisterCallback(measurement, () => this.RecordAttributedValue<T>(measurement, (value, attributes) => counter.Add(value, attributes)));
        }

        /// <summary>
        /// Creates an asynchronous UpDownCounter instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateAsynchronousUpDownCounter<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);
            meter.CreateObservableUpDownCounter<T>(
                measurement.SignalName,
                () => this.CreateMeasurement<T>(measurement),
                metric.Unit,
                metric.Description);
        }

        /// <summary>
        /// Creates a synchronous UpDownCounter instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateUpDownCounter<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);
            var counter = meter.CreateUpDownCounter<T>(measurement.SignalName, metric.Unit, metric.Description);
            this.dataStores.SignalStore.RegisterCallback(measurement, () => this.RecordAttributedValue<T>(measurement, (value, attributes) => counter.Add(value, attributes)));
        }

        /// <summary>
        /// Creates a synchronous histogram instrument and the corresponding signal store entry.
        /// </summary>
        /// <typeparam name="T">The type of the signal stored.</typeparam>
        /// <param name="measurement">The measurement for which the instrument should be created.</param>
        /// <param name="context">The current parsing context.</param>
        /// <param name="meter">The meter to which this instrument should be added.</param>
        private void CreateHistogram<T>(OtelMeasurement measurement, ParsingContext context, Meter meter) where T : struct
        {
            var metric = new OtelMetric<T>(
                    default(T),
                    this.embeddedExpressionParser.Expand(measurement.Description, context),
                    this.embeddedExpressionParser.Expand(measurement.Unit, context),
                    new List<OtelAttribute>());

            this.dataStores.SignalStore.StoreValue<T>(measurement, metric);

            Histogram<T>? histogram = null;

            if (measurement.HistogramBucketBoundaries != null && measurement.HistogramBucketBoundaries.Count > 0)
            {
                var list = TypeHelper.Parse<T>(measurement.HistogramBucketBoundaries);
                var readonlyList = list.AsReadOnly<T>();
                var advice = new InstrumentAdvice<T>() { HistogramBucketBoundaries = readonlyList };
                histogram = meter.CreateHistogram<T>(measurement.SignalName, metric.Unit, metric.Description, advice: advice);
            }
            else
            {
                histogram = meter.CreateHistogram<T>(measurement.SignalName, metric.Unit, metric.Description);
            }

            if (histogram != null)
            {
                this.dataStores.SignalStore.RegisterCallback(measurement, () => this.RecordAttributedValue<T>(measurement, (value, attributes) => histogram.Record(value, attributes)));
            }
        }

        /// <summary>
        /// Transforms a value from the signal store into a measurement to be used by the open telementry instruments.
        /// </summary>
        /// <typeparam name="TPayload">The type of the value.</typeparam>
        /// <param name="measurement">The measurement that should be written to the store.</param>
        /// <returns>The created measurement.</returns>
        private Measurement<TPayload> CreateMeasurement<TPayload>(OtelMeasurement measurement) where TPayload : struct
        {
            var metric = this.dataStores.SignalStore.GetValue<TPayload>(measurement);

            this.internalLogger.LogDebug("Providing measurement ({Value}) with attributes ({Attributes}).", metric.Value.ToString().SanitizeForLog(), string.Join(",", metric.Attributes.Select(attribute => attribute.Key.SanitizeForLog() + ": " + attribute.Value.ToString().SanitizeForLog())));

            return new Measurement<TPayload>(
                value: metric.Value,
                tags: metric.Attributes.ToKeyValuePairs()
            );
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

            foreach (var tracerProvider in this.tracerProviders)
            {
                tracerProvider.ForceFlush();
                tracerProvider.Dispose();
            }

            foreach (var meterProvider in this.meterProviders)
            {
                meterProvider.Dispose();
            }

            foreach (var loggerFactory in this.loggerFactoryMap.Values)
            {
                loggerFactory.Dispose();
            }

            this.dataStores.LoggerStore.DeleteStore();
        }
    }
}
