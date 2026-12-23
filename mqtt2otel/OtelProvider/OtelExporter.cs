using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using mqtt2otel.Manifest;
using OpenTelemetry.Proto.Collector.Logs.V1;
using OpenTelemetry.Proto.Collector.Metrics.V1;
using OpenTelemetry.Proto.Collector.Trace.V1;

namespace mqtt2otel.OtelProvider
{
    /// <summary>
    /// Represents an exporter for exporting data to an otel client.
    /// </summary>
    public class OtelExporter : IOtelExporter
    {
        /// <summary>
        /// The cancelation token for ending the periodic timer, that is responsible for sending async data, or sync data that has not yet completed its batch size..
        /// </summary>
        private readonly CancellationTokenSource cts = new();

        /// <summary>
        /// The periodic timer, that is responsible for sending async data, or sync data that has not yet completed its batch size..
        /// </summary>
        private readonly PeriodicTimer timer;

        /// <summary>
        /// The task that controls the loop for the periodic timer.
        /// </summary>
        private readonly Task loop;

        /// <summary>
        /// The logger used for internal logging.
        /// </summary>
        private ILogger<OtelExporter> internalLogger;

        /// <summary>
        /// A value indicating whether the exporter is currently blocked.
        /// 
        /// A blocked exporter will not send any data to the client until it is unblocked. This is done to avoid unnecessary
        /// traffic to a currently unreachable client.
        /// </summary>
        private bool isBlocked = false;

        /// <summary>
        /// If <see cref="isBlocked"/> is true, the item is blocked until this time is reached. Afterwards it can be unblocked.
        /// </summary>
        private DateTime blockedUntil = DateTime.UtcNow;

        /// <summary>
        /// Gets the connection associated with the exporter.
        /// </summary>
        public OtelServerConnection Connection { get; private set; }

        /// <summary>
        /// Gets or sets the resources, that are associated with the exporter.
        /// </summary>
        public List<OtelResourceBuffer> Resources { get; set; } = new();

        /// <summary>
        /// Gets the connection headers as a dictionary.
        /// </summary>
        public Dictionary<string, string> Headers { get; private set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="OtelExporter"/>.
        /// </summary>
        /// <param name="internalLogger">The logger used for internal logging.</param>
        /// <param name="connection">The connection information describing the exporter.</param>
        public OtelExporter(ILogger<OtelExporter> internalLogger, OtelServerConnection connection)
        {
            this.internalLogger = internalLogger;
            this.Connection = connection;
            this.Headers = this.SplitHeaderString(connection.Endpoint.Headers);

            if (connection.PeriodicExportIntervalInMs == null) connection.PeriodicExportIntervalInMs = 5000;
            if (connection.PeriodicExportIntervalInMs < 100) connection.PeriodicExportIntervalInMs = 100;

            this.timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Convert.ToDouble(connection.PeriodicExportIntervalInMs)));
            this.loop = Task.Run(RunPeriodicTimerAsync);   // runs on a thread-pool thread
        }

        /// <summary>
        /// Called when a metric, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the metric.</param>
        /// <param name="metric">The metric that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceMetricWasUpdated(OtelResourceBuffer resource, OtelMetricBuffer metric, DataPointAddedEventArgs args)
        {
            if (this.Connection.ExportProcessorType == OpenTelemetry.ExportProcessorType.Batch && args.Count < this.Connection.BatchSize) return;

            var metrics = new OtelMetricBuffer[] { metric };
            await this.TryExportMetrics(resource, metrics);
        }

        /// <summary>
        /// Called when a trace, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the trace.</param>
        /// <param name="trace">The trace that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceTraceWasUpdated(OtelResourceBuffer resource, OtelTraceBuffer trace, SpanAddedEventArgs args)
        {
            if (this.Connection.ExportProcessorType == OpenTelemetry.ExportProcessorType.Batch && args.Count < this.Connection.BatchSize) return;

            var traces = new OtelTraceBuffer[] { trace };
            await this.TryExportTraces(resource, traces);
        }

        /// <summary>
        /// Called when a log entry, that is controlled by an associated resource was updated.
        /// </summary>
        /// <param name="resource">The resource, that controls the log entry.</param>
        /// <param name="logEntry">The log entry that has been updated.</param>
        /// <param name="args">The event args, containing further information about the update.</param>
        public async Task ResourceLogWasUpdated(OtelResourceBuffer resource, OtelLogBuffer logEntry, LogAddedEventArgs args)
        {
            if (this.Connection.ExportProcessorType == OpenTelemetry.ExportProcessorType.Batch && args.Count < this.Connection.BatchSize) return;

            var logEntries = new OtelLogBuffer[] { logEntry };
            await this.TryExportLogs(resource, logEntries);
        }

        /// <summary>
        /// Flushes all data to the otel client.
        /// </summary>
        public async Task FlushAsync()
        {
            foreach (var resource in this.Resources)
            {
                var metrics = resource.Metrics.ToArray();

                await TryExportMetrics(resource, metrics);
                await TryExportTraces(resource, new OtelTraceBuffer[] { resource.Trace });
                await TryExportLogs(resource, new OtelLogBuffer[] { resource.Logging });
            }
        }

        /// <summary>
        /// Tries to export log entríes.
        /// 
        /// If export is not successfull, then then further exports are blocked, to avoid accumulated errors.
        /// 
        /// If export was successful, the buffers are emptied and all logs of the resource are freed.
        /// </summary>
        /// <param name="resource">The resource containing the logs.</param>
        /// <param name="logs">The logs to be exported.</param>
        /// <returns>A value indicating, whether the export was successful. A partial success returns true.</returns>
        private async Task<bool> TryExportLogs(OtelResourceBuffer resource, OtelLogBuffer[] logs)
        {
            try
            {
                if (this.isBlocked)
                {
                    if (!this.TryUnblock()) return false;
                }

                foreach (var log in logs)
                {
                    await log.Block();
                }

                var success = await this.ExportLogs(await resource.CreateLogs(logs));

                if (success)
                {
                    await resource.ClearLogBuffers(logs);
                }
                else
                {
                    this.Block();
                }
            }
            catch (Exception ex)
            {
                this.internalLogger.LogError(ex, "Could not flush logs.");
                this.Block();
            }
            finally
            {
                resource.UnblockLogs(logs);
            }

            return true;
        }

        /// <summary>
        /// Tries to export traces.
        /// 
        /// If export is not successfull, then then further exports are blocked, to avoid accumulated errors.
        /// 
        /// If export was successful, the buffers are emptied and all logs of the resource are freed.
        /// </summary>
        /// <param name="resource">The resource containing the traces.</param>
        /// <param name="logs">The traces to be exported.</param>
        /// <returns>A value indicating, whether the export was successful. A partial success returns true.</returns>
        private async Task<bool> TryExportTraces(OtelResourceBuffer resource, OtelTraceBuffer[] traces)
        {
            try
            {
                if (this.isBlocked)
                {
                    if (!this.TryUnblock()) return false;
                }

                foreach (var trace in traces)
                {
                    await trace.Block();
                }

                var success = await this.ExportTraces(await resource.CreateTraces(traces));

                if (success)
                {
                    await resource.ClearTraceBuffers(traces);
                }
                else
                {
                    this.Block();
                }
            }
            catch (Exception ex)
            {
                this.internalLogger.LogError(ex, "Could not flush traces.");
                this.Block();
            }
            finally
            {
                resource.UnblockTraces(traces);
            }

            return true;
        }

        // <summary>
        /// Tries to export metrics.
        /// 
        /// If export is not successfull, then then further exports are blocked, to avoid accumulated errors.
        /// 
        /// If export was successful, the buffers are emptied and all logs of the resource are freed.
        /// </summary>
        /// <param name="resource">The resource containing the metrics.</param>
        /// <param name="logs">The metrics to be exported.</param>
        /// <returns>A value indicating, whether the export was successful. A partial success returns true.</returns>
        private async Task<bool> TryExportMetrics(OtelResourceBuffer resource, OtelMetricBuffer[] metrics)
        {
            try
            {
                if (this.isBlocked)
                {
                    if (!this.TryUnblock()) return false;
                }

                foreach (var metric in metrics)
                {
                    await metric.Block();
                }

                var success = await this.ExportMetrics(await resource.CreateMetrics(metrics));

                if (success)
                {
                    resource.ClearMetricBuffers(metrics);
                }
                else
                {
                    this.Block();
                }
            }
            catch (Exception ex)
            {
                this.internalLogger.LogError(ex, "Could not flush metrics.");
                this.Block();
            }
            finally
            {
                resource.UnblockMetrics(metrics);
            }

            return true;
        }

        /// <summary>
        /// Safely disposes the exporter.
        /// </summary>
        public async ValueTask DisposeAsync()
        {
            this.cts.Cancel();
            await this.loop;
            this.timer.Dispose();
            this.cts.Dispose();
            await this.FlushAsync();
        }

        /// <summary>
        /// Blocks the exporter.
        /// </summary>
        private void Block()
        {
            int durationInS = 5;
            this.internalLogger.LogWarning($"Blocking exporter due to problems reaching the client for {durationInS} seconds");
            this.blockedUntil = DateTime.Now + TimeSpan.FromSeconds(durationInS);
            this.isBlocked = true;
        }

        /// <summary>
        /// Unblocks the exporter if the grace perios is exceeded, so that it can export metrics again.
        /// </summary>
        private bool TryUnblock()
        {
            if (this.blockedUntil > DateTime.Now) return false;

            this.internalLogger.LogInformation($"Unblocking exporter.");
            this.isBlocked = false;

            return true;
        }

        /// <summary>
        /// Exports the provided data.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        private async Task<bool> ExportMetrics(ExportMetricsServiceRequest request)
        {
            bool success = true;

            switch (this.Connection.OtlpExportProtocol)
            {
                case OpenTelemetry.Exporter.OtlpExportProtocol.Grpc:
                    success = await this.ExportMetricsToGrpc(request);
                    break;
                case OpenTelemetry.Exporter.OtlpExportProtocol.HttpProtobuf:
                    success = await this.ExportMetricsToHttp(request);
                    break;
            }

            return success;
        }

        /// <summary>
        /// Exports the provided data.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        private async Task<bool> ExportTraces(ExportTraceServiceRequest request)
        {
            bool success = true;

            switch (this.Connection.OtlpExportProtocol)
            {
                case OpenTelemetry.Exporter.OtlpExportProtocol.Grpc:
                    success = await this.ExportTracesToGrpc(request);
                    break;
                case OpenTelemetry.Exporter.OtlpExportProtocol.HttpProtobuf:
                    success = await this.ExportTracesToHttp(request);
                    break;
            }

            return success;
        }

        /// <summary>
        /// Exports the provided data.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        private async Task<bool> ExportLogs(ExportLogsServiceRequest request)
        {
            bool success = true;

            switch (this.Connection.OtlpExportProtocol)
            {
                case OpenTelemetry.Exporter.OtlpExportProtocol.Grpc:
                    success = await this.ExportLogsToGrpc(request);
                    break;
                case OpenTelemetry.Exporter.OtlpExportProtocol.HttpProtobuf:
                    success = await this.ExportLogsToHttp(request);
                    break;
            }

            return success;
        }

        /// <summary>
        /// Exports the provided data via grpc protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportMetricsToGrpc(ExportMetricsServiceRequest request)
        {
            var headers = new Grpc.Core.Metadata();
            foreach (var header in this.Headers)
            {
                headers.Add(header.Key, header.Value);
            }


            using var channel = GrpcChannel.ForAddress(this.Connection.Endpoint.FullAddress);
            var client = new MetricsService.MetricsServiceClient(channel);

            // For TLS, use an https:// address. With a self-signed certificate you'll need to configure
            // the HttpClientHandler on the channel, e.g.via GrpcChannelOptions.HttpHandler.

            try
            {
                var grpcResponse = await client.ExportAsync(
                    request,
                    deadline: DateTime.UtcNow.AddSeconds(10));

                if (grpcResponse.PartialSuccess is { RejectedDataPoints: > 0 } partial)
                {
                    this.internalLogger.LogWarning($"Rejected {partial.RejectedDataPoints} data points: {partial.ErrorMessage}");
                }

                return true;
            }
            catch (RpcException ex)
            {
                this.internalLogger.LogError($"Export failed: {ex.StatusCode} - {ex.Status.Detail}");
                return false;
            }
        }

        /// <summary>
        /// Exports the provided data via grpc protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportTracesToGrpc(ExportTraceServiceRequest request)
        {
            var headers = new Grpc.Core.Metadata();
            foreach (var header in this.Headers)
            {
                headers.Add(header.Key, header.Value);
            }


            using var channel = GrpcChannel.ForAddress(this.Connection.Endpoint.FullAddress);
            var client = new TraceService.TraceServiceClient(channel);

            // For TLS, use an https:// address. With a self-signed certificate you'll need to configure
            // the HttpClientHandler on the channel, e.g.via GrpcChannelOptions.HttpHandler.

            try
            {
                var grpcResponse = await client.ExportAsync(request, deadline: DateTime.UtcNow.AddSeconds(10));

                if (grpcResponse.PartialSuccess is { RejectedSpans: > 0 } partial)
                {
                    this.internalLogger.LogWarning($"Rejected {partial.RejectedSpans} data points: {partial.ErrorMessage}");
                }

                return true;
            }
            catch (RpcException ex)
            {
                this.internalLogger.LogError(ex, $"Export of spans failed: {ex.StatusCode} - {ex.Status.Detail}");
                return false;
            }
        }

        /// <summary>
        /// Exports the provided data via grpc protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportLogsToGrpc(ExportLogsServiceRequest request)
        {
            var headers = new Grpc.Core.Metadata();
            foreach (var header in this.Headers)
            {
                headers.Add(header.Key, header.Value);
            }


            using var channel = GrpcChannel.ForAddress(this.Connection.Endpoint.FullAddress);
            var client = new LogsService.LogsServiceClient(channel);

            // For TLS, use an https:// address. With a self-signed certificate you'll need to configure
            // the HttpClientHandler on the channel, e.g.via GrpcChannelOptions.HttpHandler.

            try
            {
                var grpcResponse = await client.ExportAsync(request, deadline: DateTime.UtcNow.AddSeconds(10));

                if (grpcResponse.PartialSuccess is { RejectedLogRecords: > 0 } partial)
                {
                    this.internalLogger.LogWarning($"Rejected {partial.RejectedLogRecords} data points: {partial.ErrorMessage}");
                }

                return true;
            }
            catch (RpcException ex)
            {
                this.internalLogger.LogError(ex, $"Export of logs failed: {ex.StatusCode} - {ex.Status.Detail}");
                return false;
            }
        }

        /// <summary>
        /// Exports the provided data via the http protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportMetricsToHttp(ExportMetricsServiceRequest request)
        {
            using var http = new HttpClient();

            var content = new ByteArrayContent(request.ToByteArray());
            content.Headers.ContentType = new("application/x-protobuf");

            var address = this.Connection.Endpoint.FullAddress;

            if (!address.EndsWith("/v1/metrics")) address += "v1/metrics";
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, address)
            {
                Content = content
            };


            foreach (var header in this.Headers)
            {
                httpRequest.Headers.Add(header.Key, header.Value);
            }

            var response = await http.SendAsync(httpRequest);
            var body = await response.Content.ReadAsByteArrayAsync();

            this.internalLogger.LogDebug("Status code {responseStatusCode}", response.StatusCode);

            if (body.Length > 0)
            {
                var result = ExportMetricsServiceResponse.Parser.ParseFrom(body);
                if (result.PartialSuccess is { } p && (p.RejectedDataPoints > 0 || p.ErrorMessage.Length > 0))
                {
                    this.internalLogger.LogWarning($"Client rejected {p.RejectedDataPoints}: {p.ErrorMessage})");
                    return true;
                }
            }

            return response.IsSuccessStatusCode;
        }

        /// <summary>
        /// Exports the provided data via the http protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportLogsToHttp(ExportLogsServiceRequest request)
        {
            using var http = new HttpClient();

            var content = new ByteArrayContent(request.ToByteArray());
            content.Headers.ContentType = new("application/x-protobuf");

            var address = this.Connection.Endpoint.FullAddress;

            if (!address.EndsWith("/v1/logs")) address += "v1/logs";
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, address)
            {
                Content = content
            };


            foreach (var header in this.Headers)
            {
                httpRequest.Headers.Add(header.Key, header.Value);
            }

            var response = await http.SendAsync(httpRequest);
            var body = await response.Content.ReadAsByteArrayAsync();

            this.internalLogger.LogDebug("Status code {responseStatusCode}", response.StatusCode);

            if (body.Length > 0)
            {
                var result = ExportLogsServiceResponse.Parser.ParseFrom(body);
                if (result.PartialSuccess is { } p && (p.RejectedLogRecords > 0 || p.ErrorMessage.Length > 0))
                {
                    this.internalLogger.LogWarning($"Client rejected {p.RejectedLogRecords}: {p.ErrorMessage})");
                    return true;
                }
            }

            return response.IsSuccessStatusCode;
        }

        /// <summary>
        /// Exports the provided data via the http protocol.
        /// </summary>
        /// <param name="request">The proto buffer data to be exported.</param>
        /// <returns>A value indicating, whether the export was successful.</returns>
        private async Task<bool> ExportTracesToHttp(ExportTraceServiceRequest request)
        {
            using var http = new HttpClient();

            var content = new ByteArrayContent(request.ToByteArray());
            content.Headers.ContentType = new("application/x-protobuf");

            var address = this.Connection.Endpoint.FullAddress;

            if (!address.EndsWith("/v1/traces")) address += "v1/traces";
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, address)
            {
                Content = content
            };


            foreach (var header in this.Headers)
            {
                httpRequest.Headers.Add(header.Key, header.Value);
            }

            var response = await http.SendAsync(httpRequest);
            var body = await response.Content.ReadAsByteArrayAsync();

            this.internalLogger.LogDebug("Status code {responseStatusCode}", response.StatusCode);

            if (body.Length > 0)
            {
                var result = ExportTraceServiceResponse.Parser.ParseFrom(body);
                if (result.PartialSuccess is { } p && (p.RejectedSpans > 0 || p.ErrorMessage.Length > 0))
                {
                    this.internalLogger.LogWarning($"Client rejected {p.RejectedSpans}: {p.ErrorMessage})");
                    return true;
                }
            }

            return response.IsSuccessStatusCode;
        }

        /// <summary>
        /// Runs the periodic timer.
        /// 
        /// This timer will update all buffered data, when triggered. 
        /// 
        /// The loop can be stopped via the cts cancellation token.
        /// </summary>
        private async Task RunPeriodicTimerAsync()
        {
            try
            {
                while (await timer.WaitForNextTickAsync(this.cts.Token))
                {
                    try
                    {
                        await this.FlushAsync();
                    }
                    catch (Exception ex)
                    {
                        // Don't let one failed export kill the loop
                        Console.WriteLine($"Flush failed: {ex.Message}");
                    }
                }
            }
            catch (OperationCanceledException) { /* shutting down */ }
        }

        /// <summary>
        /// Splits the header string in a dictionary of keys and values.
        /// </summary>
        /// <param name="headersString">The provided header string.</param>
        /// <returns>The header dictionary.</returns>
        private Dictionary<string, string> SplitHeaderString(string? headersString)
        {
            var headerDict = new Dictionary<string, string>();

            if (!string.IsNullOrWhiteSpace(headersString))
            {
                var headers = headersString.Split(',');

                foreach (var h in headers)
                {
                    var parts = h.Split(new[] { ':', '=' }, 2);

                    if (parts == null || parts.Length != 2) continue;

                    headerDict[parts[0].Trim().Replace("\"", "").ReplaceLineEndings("")] = parts[1].Trim().Replace("\"", "").ReplaceLineEndings("");
                }
            }

            return headerDict;
        }
    }
}
