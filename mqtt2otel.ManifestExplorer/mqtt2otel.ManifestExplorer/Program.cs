using Microsoft.Extensions.Options;
using mqtt2otel.ManifestExplorer.Components;
using mqtt2otel.ManifestExplorer.Meters;
using mqtt2otel.ManifestExplorer.Services;
using mqtt2otel.ManifestExplorer.Settings;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace mqtt2otel.ManifestExplorer
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            string configFileName = "/config/appsettings.json";
            if (File.Exists(configFileName))
            {
                builder.Configuration.Sources.Clear(); // remove default appsettings.json
                builder.Configuration.AddJsonFile(configFileName, optional: false, reloadOnChange: true);
            }

            // Add services to the container.
            builder.Services.AddRazorComponents()
                    .AddInteractiveServerComponents();
            //.AddInteractiveWebAssemblyComponents();

            builder.Services.AddControllers();
            builder.Services.AddBlazorBootstrap();

            builder.Services.Configure<ServerApiOptions>(builder.Configuration.GetSection("ServerApi"));
            builder.Services.Configure<FeatureToggles>(builder.Configuration.GetSection("FeatureToggles"));

            var filePath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "version.txt");
            var appInfo = new ApplicationInfo(filePath ?? string.Empty);
            builder.Services.AddSingleton<ApplicationInfo>(appInfo);
            builder.Services.AddSingleton<UsageMeter>();
            builder.Services.AddSingleton<RealUserMonitoring>();

            builder.Services.AddHttpClient("ServerAPI", (serviceProvider, client) =>
            {
                var opts = serviceProvider.GetRequiredService<IOptions<ServerApiOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseAddress);
            });

            var otelSettings = builder.Configuration.GetSection("Otel").Get<OtelSettings>();

            if (otelSettings != null)
            {
                builder.Services.AddOpenTelemetry()
                         .WithMetrics(metrics =>
                         {
                             metrics.AddMeter(nameof(UsageMeter));

                             metrics.AddOtlpExporter(options =>
                             {
                                 options.Endpoint = SignalUri(otelSettings.Endpoint.Uri, otelSettings.OtlpExportProtocol, "v1/metrics");
                                 options.Protocol = otelSettings.OtlpExportProtocol;
                                 options.ExportProcessorType = otelSettings.ExportProcessorType;
                                 options.Headers = otelSettings.Headers;
                             });

                             metrics.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(otelSettings.ServiceName, otelSettings.ServiceNamespace));

                         })
                         .WithLogging(logs =>
                         {
                             logs.AddOtlpExporter(options =>
                             {
                                 options.Endpoint = SignalUri(otelSettings.Endpoint.Uri, otelSettings.OtlpExportProtocol, "v1/logs");
                                 options.Protocol = otelSettings.OtlpExportProtocol;
                                 options.ExportProcessorType = otelSettings.ExportProcessorType;
                                 options.Headers = otelSettings.Headers;
                             });

                             logs.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(otelSettings.ServiceName, otelSettings.ServiceNamespace));
                         });
            }

            var app = builder.Build();

            appInfo.IsTestEnvironment = app.Configuration.GetValue<bool>("UseTestMode");

            // Configure the HTTP request pipeline.
            //if (app.Environment.IsDevelopment())
            //{
            //    app.UseWebAssemblyDebugging();
            //}
            //else
            //{
                app.UseExceptionHandler("/Error");
            //}

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseAntiforgery();

            app.MapStaticAssets();
            app.MapControllers();
            app.MapRazorComponents<App>()
                //.AddInteractiveWebAssemblyRenderMode()
                .AddInteractiveServerRenderMode();
            //.AddAdditionalAssemblies(typeof(Client._Imports).Assembly);

            app.Run();
        }

        static Uri SignalUri(string baseUri, OtlpExportProtocol protocol, string signalPath)
        {
            return protocol == OtlpExportProtocol.HttpProtobuf
                ? new Uri(new Uri(baseUri.TrimEnd('/') + "/"), signalPath)
                : new Uri(baseUri); // gRPC needs no path
        }
    }
}
