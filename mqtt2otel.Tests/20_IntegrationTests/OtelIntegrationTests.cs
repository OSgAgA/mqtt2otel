using Microsoft.Extensions.Logging;
using Moq;
using mqtt2otel.Helper;
using mqtt2otel.InternalMetrics;
using mqtt2otel.Metadata;
using mqtt2otel.OtelProvider;
using mqtt2otel.Parser;
using mqtt2otel.Provider;
using mqtt2otel.Tests.Helper;
using System;
using System.Collections.Generic;
using System.Text;

namespace mqtt2otel.Tests._20_IntegrationTests
{
    public class OtelIntegrationTests
    {
        [Fact]
        public async Task ShouldReceiveMetric()
        {
            var yaml = """
                       Version: 1.0
                
                       OtelConnections:
                         - Name: "Local"
                           ServiceName: "mqtt2otel"
                           ServiceNamespace: "dev-mqtt2otel"
                           ExportProcessorType: "Simple"
                           OtlpExportProtocol: "Grpc"
                           Endpoint:
                             Protocol: "http"
                             Port: 32014
                             Address: "192.168.1.9"
                             EnableTls: false

                       Processors:
                       - Name: "Test processor"
                         Mqtt:
                           Subscriptions:
                            - Name: "Temperature"
                              Topic: "sensors/temperature"
                         Otel:
                           Metrics:
                             -  Name: "Test_Metric"
                                Description: "The current power consumption at the time of measurement in Watt."
                                Attributes:
                                  - Key: "TestAttribute"
                                    Value: "TestValue"
                                SignalDataType: Double
                                Instrument: Gauge
                                Unit: "W"
                                Value: "PAYLOAD()"
                       """;

            var manifest = ManifestHelper.ReadManifestFromString(yaml);
            manifest.Initialize();

            var internalLogger = new Mock<ILogger<OtelCoordinator>>();
            var payloadParser = new PayloadParser();
            var embeddedExpressionParser = new EmbeddedExpressionParser(payloadParser);

            var dataStores = GenericHelper.GetDataStores(payloadParser, embeddedExpressionParser);
            var exportBuilder = new OtelTestExporterBuilder();
            var dateTimeProvider = new DefaultDateTimeProvider();
            var exporterFactory = new DebugOtelExporterFactory();

            using (var otelCoordinator = new OtelCoordinator(internalLogger.Object, exportBuilder, dataStores, new OtelInternalMeter(), embeddedExpressionParser, new ApplicationSettings(), 
                                                             new OtelCollector(isActive: false), dateTimeProvider, exporterFactory))
            {
                otelCoordinator.Connect(manifest);

                var subscription = manifest.Processors[0].Mqtt.Subscriptions[0];
                var rule = manifest.Processors[0].Otel.Metrics[0];

                var measurement = OtelMeasurement.FromRule(rule, payloadParser, embeddedExpressionParser, ParsingContext.CreateEmpty(dateTimeProvider.GetUtcNow()));
                measurement.Attributes = rule.Attributes;

                measurement.Value = 42.0;

                dataStores.SignalStore.UpdateValue<double>(measurement, ParsingContext.CreateEmpty(dateTimeProvider.GetUtcNow()));
            }

            var metrics = MetricTestData.FromExporters(exporterFactory.Exporters);

            Assert.Single(metrics);
            var metric = metrics[0];
            Assert.Equal("Test_Metric", metric.Name);
            Assert.Equal("DoubleGauge", metric.MetricType.ToString());
            Assert.Equal("W", metric.Unit);
            Assert.Equal("The current power consumption at the time of measurement in Watt.", metric.Description);

            int count = 0;
            foreach (var metricPoint in metric.MetricPoints)
            {
                count++;
                Assert.Equal(42.0, metricPoint.Value);
                Assert.Single(metricPoint.Tags);
                var enumerator = metricPoint.Tags.GetEnumerator();
                enumerator.MoveNext();
                var keyValue = enumerator.Current;
                Assert.Equal("TestAttribute", keyValue.Key.ToString());
                Assert.Equal("TestValue", keyValue.Value?.ToString());
            }

            Assert.Equal(1, count);
        }

        [Fact]
        public async Task ShouldReceiveLogEntry()
        {
            var yaml = """
                       Version: 1.0
                
                       OtelConnections:
                         - Name: "Local"
                           ServiceName: "mqtt2otel"
                           ServiceNamespace: "dev-mqtt2otel"
                           ExportProcessorType: "Simple"
                           OtlpExportProtocol: "Grpc"
                           Endpoint:
                             Protocol: "http"
                             Port: 32014
                             Address: "192.168.1.9"
                             EnableTls: false

                       Processors:
                       - Name: "Test processor"
                         Mqtt:
                           Subscriptions:
                            - Name: "Temperature"
                              Topic: "sensors/temperature"
                         Otel:
                           Logs:
                             -  Name: "Test_Log"
                                Description: "A simple log message rule."
                                PayloadType: Text
                       """;

            var manifest = ManifestHelper.ReadManifestFromString(yaml);
            manifest.Initialize();

            var internalLogger = new Mock<ILogger<OtelCoordinator>>();
            var payloadParser = new PayloadParser();
            var embeddedExpressionParser = new EmbeddedExpressionParser(payloadParser);

            var dataStores = GenericHelper.GetDataStores(payloadParser, embeddedExpressionParser);
            var exportBuilder = new OtelTestExporterBuilder();
            var dateTimeProvider = new DefaultDateTimeProvider();

            using var otelCoordinator = new OtelCoordinator(internalLogger.Object, exportBuilder, dataStores, new OtelInternalMeter(), embeddedExpressionParser, new ApplicationSettings(), 
                                                            new OtelCollector(isActive: false), dateTimeProvider, new DebugOtelExporterFactory());
            otelCoordinator.Connect(manifest);

            var logRule = manifest.Processors[0].Otel.Logs[0];

            var logger = dataStores.LoggerStore.GetLogger(logRule.InternalId);
            logger.ProcessLogMessage(new MqttMessage( dateTimeProvider.GetUtcNow(), payload: "This is a test message", topic: "sensors/temperature"), logRule, new List<Variable>(), internalLogger.Object, logRule.Attributes);

            Assert.Single(exportBuilder.GetAllLogs());
            var logEntry = exportBuilder.GetAllLogs().First().Value;
            Assert.Equal("This is a test message", logEntry.Body);
        }

        [Fact]
        public async Task ShouldReceiveTransformedLogEntryWithCorrectTimestampAndLogLevel()
        {
            var yaml = """
                       Version: 1.0
                
                       OtelConnections:
                         - Name: "Local"
                           ServiceName: "mqtt2otel"
                           ServiceNamespace: "dev-mqtt2otel"
                           ExportProcessorType: "Simple"
                           OtlpExportProtocol: "Grpc"
                           Endpoint:
                             Protocol: "http"
                             Port: 32014
                             Address: "192.168.1.9"
                             EnableTls: false

                       Processors:
                       - Name: "Test processor"
                         Mqtt:
                           Subscriptions:
                            - Name: "Temperature"
                              Topic: "sensors/temperature"
                         Otel:
                           Logs:
                             -  Name: "Test_Log"
                                Description: "A simple log message rule."
                                Transform: "GROK('%{TIMESTAMP_ISO8601:otel_timestamp} %{WORD:otel_loglevel} %{GREEDYDATA:otel_message}')"
                                PayloadType: Json
                       """;

            var manifest = ManifestHelper.ReadManifestFromString(yaml);
            manifest.Initialize();

            var internalLogger = new Mock<ILogger<OtelCoordinator>>();
            var payloadParser = new PayloadParser();
            var embeddedExpressionParser = new EmbeddedExpressionParser(payloadParser);

            var dataStores = GenericHelper.GetDataStores(payloadParser, embeddedExpressionParser);
            var exportBuilder = new OtelTestExporterBuilder();
            var dateTimeProvider = new DefaultDateTimeProvider();

            using var otelCoordinator = new OtelCoordinator(internalLogger.Object, exportBuilder, dataStores, new OtelInternalMeter(), embeddedExpressionParser, new ApplicationSettings(), 
                                                            new OtelCollector(isActive: false), dateTimeProvider, new DebugOtelExporterFactory());
            otelCoordinator.Connect(manifest);

            var logRule = manifest.Processors[0].Otel.Logs[0];

            var logger = dataStores.LoggerStore.GetLogger(logRule.InternalId);
            logger.ProcessLogMessage(new MqttMessage( dateTimeProvider.GetUtcNow(), payload: "2026-01-31T15:42Z WARN This is a simple log message.", topic: "sensors/temperature"), logRule, new List<Variable>(), internalLogger.Object, logRule.Attributes);

            Assert.Single(exportBuilder.GetAllLogs());
            var logEntry = exportBuilder.GetAllLogs().First().Value;
            Assert.Equal("This is a simple log message.", logEntry.Body);
            Assert.Equal(LogLevel.Warning, logEntry.LogLevel);
            Assert.Equal(new DateTime(2026, 1, 31, 15, 42, 0), logEntry.Timestamp);
        }
    }
}
