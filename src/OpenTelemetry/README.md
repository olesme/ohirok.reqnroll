# Ohirok.OpenTelemetry.ReqnrollPlugin

Traces Reqnroll test runs with OpenTelemetry: one trace per run, with a span for each feature, scenario, step and hook,
their results and errors. Install the package, point it at a collector, and the run shows up in Jaeger, Grafana Tempo,
Zipkin, Honeycomb or any other OpenTelemetry backend, with no code.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md); built on the [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md), so it works together with the other plugins built on it.

## Installation

```bash
dotnet add package Ohirok.OpenTelemetry.ReqnrollPlugin
```

By default the spans go over OTLP to the standard local endpoint (`localhost:4317`); set the endpoint as for any
OpenTelemetry application, in `reqnroll.json` or through the `OTEL_EXPORTER_OTLP_*` environment variables:

```json
{
  "openTelemetry": {
    "endpoint": "http://localhost:4317",
    "serviceName": "checkout-tests"
  }
}
```

## What a trace looks like

```text
Reqnroll test run
├─ Feature: Checkout
│  ├─ Scenario: Pay by card
│  │  ├─ BeforeScenario Hooks.StartBrowser
│  │  ├─ Given a basket with two items
│  │  ├─ When the customer pays by card
│  │  │  └─ POST /payments            (HttpClient span, then the payment service's own spans)
│  │  ├─ Then the payment is confirmed   ✖ error, with the exception
│  │  └─ AfterScenario Hooks.CloseBrowser
│  └─ Scenario: Pay by voucher
└─ Feature: Delivery
```

- **Spans from Reqnroll's own events**, not from your hooks: a scenario span always ends, also when a step throws or a
  hook is skipped, and features and scenarios running in parallel land under the right parent.
- **The step's span is current while the step runs.** Spans your code starts inside a step or hook nest under it,
  HttpClient calls included, and outgoing requests carry its trace context (`traceparent`), so the traces of the system
  under test join the test's trace.
- **Results.** A failed scenario, step or hook has the error status and an `exception` event (type, message, stack
  trace); a feature and the run say how many scenarios failed. Pending, undefined and ambiguous steps are errors too;
  skipped steps are not (their `reqnroll.step.status` says `Skipped`).
- **Attributes.** The OpenTelemetry test conventions (`test.suite.name`, `test.case.name`, `test.case.result.status`,
  `test.suite.run.status`) and `reqnroll.*`: feature and scenario tags, scenario outline arguments
  (`reqnroll.scenario.argument.<name>`), step keyword, text and status, hook type and method (`code.function.name`).
- **Retries.** With [Ohirok.Retry](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Retry/README.md), each
  attempt of a retried scenario is its own scenario span, the failed ones with their errors.

## Configuration

| Key | Default | Meaning |
| --- | --- | --- |
| `openTelemetry.exporter` | `otlp` | `otlp`, `console`, or `none`: only the `Ohirok.Reqnroll` activity source, for a tracer provider of your own (below). |
| `openTelemetry.endpoint` | exporter default | OTLP endpoint; also `OTEL_EXPORTER_OTLP_ENDPOINT`. With `http/protobuf`, give the full URL, ending in `/v1/traces`. |
| `openTelemetry.protocol` | exporter default | `grpc` or `http/protobuf`; also `OTEL_EXPORTER_OTLP_PROTOCOL`. Use `http/protobuf` on .NET Framework. |
| `openTelemetry.serviceName` | `OTEL_SERVICE_NAME`, else `reqnroll-tests` | The spans' `service.name`. |
| `openTelemetry.sources` | `[]` | More activity sources to export with the test spans: `System.Net.Http` (HttpClient calls, .NET 9 and later), or your application's when it runs in the test process. |
| `openTelemetry.traceUrl` | none | A link to each scenario's trace, written to the scenario: a URL with `{traceId}` and `{spanId}` (below). |
| `openTelemetry.bindingInvokerOrder` | `3000` | Position in the binding-invoker chain; the highest order is closest to the step (see the [SDK README](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md)). |

The other standard variables work as in any OpenTelemetry .NET application (`OTEL_EXPORTER_OTLP_HEADERS`,
`OTEL_RESOURCE_ATTRIBUTES`, ...). The spans are exported in batches and flushed when the run ends.

**No collector running.** Export fails quietly and the run ends a few seconds later, after the last attempt. To switch
tracing off for local runs, set `OTEL_SDK_DISABLED=true`, or `"exporter": "none"`.

## A link from each scenario to its trace

With `traceUrl` set, each scenario gets a *Trace of this scenario* link to your tracing UI. The
[Ohirok report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md) shows it under the
scenario's first step, open, so a failed scenario's trace is one click from its error:

```json
{
  "openTelemetry": {
    "endpoint": "http://localhost:4317",
    "traceUrl": "http://localhost:16686/trace/{traceId}?uiFind={spanId}"
  }
}
```

`{traceId}` is the run's trace and `{spanId}` the scenario's span; the example is Jaeger's, which opens the run's trace
with the scenario highlighted. A retried scenario gets a link per attempt. The link is written while the first step
runs, since Reqnroll keeps a scenario's output only from inside its steps and hooks; a scenario whose steps never run
(a failed `[BeforeScenario]` hook, for instance) has none.

## A tracer provider of your own

With `"exporter": "none"` the plugin only produces the spans; subscribe to them in your own provider, for example one
that also traces your application in the test process:

```csharp
using OpenTelemetry;
using OpenTelemetry.Trace;
using Ohirok.Telemetry;

[Binding]
public static class Tracing
{
    private static TracerProvider? _provider;

    [BeforeTestRun]
    public static void Start()
    {
        _provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(OhirokTracing.ActivitySourceName, "MyApp")
            .AddOtlpExporter()
            .Build();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _provider.Dispose();
    }
}
```

The run span is started at the first feature, with the run's start time, so a provider created in `[BeforeTestRun]`
receives it. It ends after the `[AfterTestRun]` hooks, so dispose the provider when the process exits, as above, not in
an `[AfterTestRun]` hook: there it would stop before the run span ends, and the trace would lose its root.

## See also

- [Ohirok Report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md): the same run as a
  standalone HTML report.
- [OpenTelemetry .NET](https://opentelemetry.io/docs/languages/dotnet/): exporters, environment variables, backends.
