using System.Runtime.InteropServices;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace FieldMaxReversed.Web.Services
{
    public class Observeability
    {
        public const string APPNAME = "FieldMaxReversed.Web";
        public static void AddOpenTelemetry(IServiceCollection services)
        {
            var version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
            var attts = new Dictionary<string, object>
            {
                ["service.name"] = APPNAME,
                ["service.version"] = version,
                ["host.name"] = Environment.MachineName,
                ["host.machineName"] = Environment.MachineName,  // metrics => Label=host__machineName
                ["os.type"] = "windows",
                ["os.description"] = RuntimeInformation.OSDescription,
            };

            services.AddOpenTelemetry()
            .WithLogging(log =>
            {
                log.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(APPNAME).AddAttributes(attts))
                .ConfigureResource(x => x.AddHostDetector())
                .AddOtlpExporter();
            })
            .WithMetrics(m =>
            {
                m.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(APPNAME).AddAttributes(attts))
                .ConfigureResource(x => x.AddHostDetector().AddOperatingSystemDetector())
                .AddProcessInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter();
            });
        }
    }
}
