using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using mqtt2otel.Helper;
using mqtt2otel.Interfaces;
using mqtt2otel.InternalLogging;
using mqtt2otel.InternalMetrics;
using mqtt2otel.OtelProvider;
using mqtt2otel.Parser;
using mqtt2otel.Provider;
using mqtt2otel.Stores;
using mqtt2otel.Transformation;
using System.Runtime.InteropServices;
using YamlDotNet.Serialization;

namespace mqtt2otel.Server
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var appSettings = Bootstrapper.ReadApplicationSettings();
            var logFactory = Bootstrapper.InitializeLogFactory(appSettings.Logging);
            var internalIds = InternalIds.ReadOrCreate(appSettings);
            var traceIdProvider = new DefaultTraceIdProvider();
            var dateTimeProvider = new DefaultDateTimeProvider();
            var localStore = new LocalStore(traceIdProvider, dateTimeProvider);

            var builder = WebApplication.CreateBuilder(args);

            var result = builder.Configuration.GetValue<bool>("UseTestMode");

            builder.Logging.ClearProviders();
            builder.Services.AddHostedService<Mqtt2OtelService>();

            builder.Services.AddSingleton<ApplicationSettings>(appSettings);
            builder.Services.AddSingleton<ILoggerFactory>(logFactory);
            builder.Services.AddSingleton<ISignalStore, SignalStore>();
            builder.Services.AddSingleton<ILoggerStore, LoggerStore>();
            builder.Services.AddSingleton<IPayloadParser, PayloadParser>();
            builder.Services.AddSingleton<IPayloadTransformation, PayloadTransformation>();
            builder.Services.AddSingleton<IEmbeddedExpressionParser, EmbeddedExpressionParser>();
            builder.Services.AddSingleton<IManifestCoordinator, ManifestCoordinator>();
            builder.Services.AddSingleton<IOtelCoordinator, OtelCoordinator>();
            builder.Services.AddSingleton<IMqttCoordinator, MqttCoordinator>();
            builder.Services.AddSingleton<Bootstrapper>();
            builder.Services.AddSingleton<IDataStores, DataStores>();
            builder.Services.AddSingleton<IOtelExporterBuilder, OtelExporterBuilder>();
            builder.Services.AddSingleton<MqttMeter>(new MqttMeter());
            builder.Services.AddSingleton<OtelInternalMeter>(new OtelInternalMeter());
            builder.Services.AddSingleton<ManifestMeter>(new ManifestMeter());
            builder.Services.AddSingleton<ProcessorMeter>(new ProcessorMeter());
            builder.Services.AddSingleton<InternalIds>(internalIds);
            builder.Services.AddSingleton<UsageTelemetryMeter>(new UsageTelemetryMeter());
            builder.Services.AddSingleton<ITraceIdProvider>(traceIdProvider);
            builder.Services.AddSingleton<IDateTimeProvider>(dateTimeProvider);
            builder.Services.AddSingleton<ITraceStore>(localStore);
            builder.Services.AddSingleton<IDynamicSubscriptionStore>(localStore);
            builder.Services.AddSingleton<OtelCollector>();
            builder.Services.AddSingleton<MessageProcessor>();
            builder.Services.AddSingleton<IOtelExporterFactory, OtelExporterFactory>();

            builder.Services.AddHttpClient("ServerAPI", (serviceProvider, client) =>
            {
                client.BaseAddress = new Uri(appSettings.BaseAddress);
            });

            builder.Services.AddControllers();
            builder.Services.AddHostedService<TraceHandlingService>();

            builder.WebHost.UseUrls(appSettings.BaseAddress);


            var app = builder.Build();

            app.MapControllers();

            app.Lifetime.ApplicationStopping.Register(() =>
            {
                var collector = app.Services.GetRequiredService<OtelCollector>();
                collector.Stop();
            });

            app.Run();
        }
    }
}
