using System.Text.Json.Serialization;
using Ohirok.PluginChains.Common;

namespace Ohirok.Telemetry
{
    /// <summary>The <c>openTelemetry</c> section of <c>reqnroll.json</c>.</summary>
    public sealed class OpenTelemetrySection
    {
        /// <summary>Where the spans go: <c>otlp</c> (an OpenTelemetry collector, Jaeger, Grafana Tempo, ...), <c>console</c>,
        /// or <c>none</c>: only the <c>Ohirok.Reqnroll</c> activity source, for a tracer provider of your own.</summary>
        [JsonPropertyName("exporter")]
        public string Exporter { get; set; } = "otlp";

        /// <summary>OTLP endpoint. Unset: the exporter's own default and the <c>OTEL_EXPORTER_OTLP_*</c> variables.</summary>
        [JsonPropertyName("endpoint")]
        public string? Endpoint { get; set; }

        /// <summary>OTLP protocol: <c>grpc</c> or <c>http/protobuf</c>. Unset: the exporter's default and
        /// <c>OTEL_EXPORTER_OTLP_PROTOCOL</c>.</summary>
        [JsonPropertyName("protocol")]
        public string? Protocol { get; set; }

        /// <summary>The <c>service.name</c> of the spans. Unset: <c>OTEL_SERVICE_NAME</c>, else <c>reqnroll-tests</c>.</summary>
        [JsonPropertyName("serviceName")]
        public string? ServiceName { get; set; }

        /// <summary>More activity sources to export with the test spans, for example <c>System.Net.Http</c> (HttpClient
        /// calls, .NET 9 and later) or your application's own when it runs in the test process.</summary>
        [JsonPropertyName("sources")]
        public List<string> Sources { get; set; } = [];

        /// <summary>A link to each scenario's trace, written to the scenario (the Ohirok report shows it): a URL with
        /// <c>{traceId}</c> and <c>{spanId}</c>, for example <c>http://localhost:16686/trace/{traceId}?uiFind={spanId}</c>
        /// for Jaeger. Unset: no link.</summary>
        [JsonPropertyName("traceUrl")]
        public string? TraceUrl { get; set; }

        /// <summary>Position of the tracing link in the binding-invoker chain; the highest order is closest to the step,
        /// so the step's span is current exactly while its method runs.</summary>
        [JsonPropertyName("bindingInvokerOrder")]
        public int BindingInvokerOrder { get; set; } = 3000;
    }

    internal static class OpenTelemetryConfig
    {
        public static OpenTelemetrySection Section => PluginConfigProvider.GetSection<OpenTelemetrySection>("openTelemetry");
    }
}
