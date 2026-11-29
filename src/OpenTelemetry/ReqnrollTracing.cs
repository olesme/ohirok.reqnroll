using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using Ohirok.PluginChains.Common.Reporting;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Events;
using Reqnroll.Infrastructure;

namespace Ohirok.Telemetry
{
    /// <summary>Names to subscribe to when you export the spans with a tracer provider of your own.</summary>
    public static class OhirokTracing
    {
        /// <summary>The activity source of the test-run, feature, scenario, step and hook spans.</summary>
        public const string ActivitySourceName = "Ohirok.Reqnroll";
    }

    /// <summary>
    /// The spans of one test run: the run, its features, scenarios, steps and hooks, from Reqnroll's execution events.
    /// One instance per run (global container); every test thread feeds it. Spans are parented explicitly through the
    /// Reqnroll context objects they belong to, never through <see cref="Activity.Current"/>, so features and scenarios
    /// running in parallel on any thread end up in the right place.
    /// </summary>
    internal sealed class ReqnrollTracing
    {
        private static readonly ActivitySource Source =
            new(OhirokTracing.ActivitySourceName, typeof(ReqnrollTracing).Assembly.GetName().Version?.ToString());

        private static readonly object NoContextManager = new();

        private readonly TracerProvider? _provider;
        private readonly object _runLock = new();
        private DateTime? _runStartedAt;
        private Activity? _run;
        private bool _runFinished;
        private int _failedScenarios;

        private readonly ConditionalWeakTable<IFeatureContext, FeatureSpan> _features = new();
        private readonly ConditionalWeakTable<IScenarioContext, Activity> _scenarios = new();
        private readonly ConditionalWeakTable<IScenarioStepContext, Activity> _steps = new();
        private readonly ConditionalWeakTable<object, Activity> _hooksByContextManager = new();

        private sealed class FeatureSpan(Activity activity)
        {
            public Activity Activity { get; } = activity;
            public int FailedScenarios;
        }

        private readonly string? _traceUrl;

        public ReqnrollTracing(OpenTelemetrySection config)
        {
            _provider = BuildProvider(config);
            _traceUrl = string.IsNullOrWhiteSpace(config.TraceUrl) ? null : config.TraceUrl;
        }

        // ---------------------------------------------------------------- test run

        public void OnTestRunStarted(TestRunStartedEvent e)
        {
            lock (_runLock) _runStartedAt ??= e.Timestamp;
        }

        /// <summary>The run span, started on first use (at the first feature or hook) with the run's start time, so a
        /// tracer provider created in a [BeforeTestRun] hook still receives it.</summary>
        private ActivityContext RunContext()
        {
            lock (_runLock)
            {
                if (_run == null && !_runFinished)
                    _run = Start("Reqnroll test run", default, _runStartedAt ?? DateTime.UtcNow, []);
                return _run?.Context ?? default;
            }
        }

        public void OnTestRunFinished(TestRunFinishedEvent e)
        {
            lock (_runLock)
            {
                if (_runFinished) return;
                _runFinished = true;
                if (_run != null)
                {
                    var failed = Volatile.Read(ref _failedScenarios);
                    _run.SetTag("test.suite.run.status", failed > 0 ? "failure" : "success");
                    if (failed > 0) _run.SetStatus(ActivityStatusCode.Error, $"{failed} scenario(s) failed");
                    Stop(_run, e.Timestamp);
                }
            }

            if (_provider != null)
            {
                _provider.ForceFlush(10_000);
                _provider.Dispose();
            }
        }

        // ---------------------------------------------------------------- features

        public void OnFeatureStarted(FeatureStartedEvent e)
        {
            var info = e.FeatureContext?.FeatureInfo;
            if (info == null) return;
            var activity = Start("Feature: " + info.Title, RunContext(), e.Timestamp,
            [
                new("test.suite.name", info.Title),
                new("reqnroll.feature.tags", info.Tags ?? []),
                new("reqnroll.feature.folder", info.FolderPath)
            ]);
            if (activity != null) Set(_features, e.FeatureContext!, new FeatureSpan(activity));
        }

        public void OnFeatureFinished(FeatureFinishedEvent e)
        {
            if (e.FeatureContext == null || !_features.TryGetValue(e.FeatureContext, out var feature)) return;
            _features.Remove(e.FeatureContext);
            var failed = Volatile.Read(ref feature.FailedScenarios);
            feature.Activity.SetTag("test.suite.run.status", failed > 0 ? "failure" : "success");
            if (failed > 0) feature.Activity.SetStatus(ActivityStatusCode.Error, $"{failed} scenario(s) failed");
            Stop(feature.Activity, e.Timestamp);
        }

        private ActivityContext FeatureContextOf(IFeatureContext? featureContext) =>
            featureContext != null && _features.TryGetValue(featureContext, out var feature) ? feature.Activity.Context : RunContext();

        // ---------------------------------------------------------------- scenarios

        public void OnScenarioStarted(ScenarioStartedEvent e)
        {
            var info = e.ScenarioContext?.ScenarioInfo;
            if (info == null) return;
            var tags = new List<KeyValuePair<string, object?>>
            {
                new("test.case.name", info.Title),
                new("test.suite.name", e.FeatureContext?.FeatureInfo?.Title),
                new("reqnroll.scenario.tags", info.CombinedTags ?? info.Tags ?? [])
            };
            if (info.Arguments != null)
                foreach (System.Collections.DictionaryEntry argument in info.Arguments)
                    tags.Add(new("reqnroll.scenario.argument." + argument.Key, argument.Value?.ToString()));

            var activity = Start("Scenario: " + info.Title, FeatureContextOf(e.FeatureContext), e.Timestamp, tags);
            if (activity != null) Set(_scenarios, e.ScenarioContext!, activity);
        }

        private readonly ConditionalWeakTable<IScenarioContext, object> _linkedScenarios = new();

        /// <summary>
        /// Writes the link to the scenario's trace once per scenario (per attempt of a retried one), from inside its first
        /// step: Reqnroll keeps output only while a step or hook runs, so a link written from the scenario's start or end
        /// event would be dropped. The Ohirok report shows it under that step.
        /// </summary>
        public void LinkTraceOnce(IContextManager contextManager)
        {
            if (_traceUrl == null || contextManager.ScenarioContext is not ScenarioContext scenarioContext) return;
            if (!_scenarios.TryGetValue(scenarioContext, out var activity)) return;
            lock (_linkedScenarios)
            {
                if (_linkedScenarios.TryGetValue(scenarioContext, out _)) return;
                _linkedScenarios.Add(scenarioContext, scenarioContext);
            }
            var url = _traceUrl
                .Replace("{traceId}", activity.TraceId.ToHexString())
                .Replace("{spanId}", activity.SpanId.ToHexString());
            scenarioContext.ScenarioContainer.Resolve<IReqnrollOutputHelper>().EmbedHtml(
                $"<a href=\"{WebUtility.HtmlEncode(url)}\" target=\"_blank\" rel=\"noopener\">Trace of this scenario</a>",
                expanded: true);
        }

        public void OnScenarioFinished(ScenarioFinishedEvent e)
        {
            if (e.ScenarioContext == null || !_scenarios.TryGetValue(e.ScenarioContext, out var activity)) return;
            _scenarios.Remove(e.ScenarioContext);

            var status = e.ScenarioContext.ScenarioExecutionStatus;
            activity.SetTag("reqnroll.scenario.status", status.ToString());
            if (status != ScenarioExecutionStatus.Skipped)
                activity.SetTag("test.case.result.status", status == ScenarioExecutionStatus.OK ? "pass" : "fail");
            if (IsFailure(status))
            {
                RecordError(activity, status.ToString(), e.ScenarioContext.TestError);
                Interlocked.Increment(ref _failedScenarios);
                if (e.FeatureContext != null && _features.TryGetValue(e.FeatureContext, out var feature))
                    Interlocked.Increment(ref feature.FailedScenarios);
            }
            Stop(activity, e.Timestamp);
        }

        private ActivityContext ScenarioContextOf(IScenarioContext? scenarioContext, IFeatureContext? featureContext) =>
            scenarioContext != null && _scenarios.TryGetValue(scenarioContext, out var scenario) ? scenario.Context : FeatureContextOf(featureContext);

        // ---------------------------------------------------------------- steps

        public void OnStepStarted(StepStartedEvent e)
        {
            var info = e.StepContext?.StepInfo;
            if (info == null) return;
            var keyword = info.StepDefinitionType.ToString();
            var activity = Start(keyword + " " + info.Text, ScenarioContextOf(e.ScenarioContext, e.FeatureContext), e.Timestamp,
            [
                new("reqnroll.step.keyword", keyword),
                new("reqnroll.step.text", info.Text)
            ]);
            if (activity != null) Set(_steps, e.StepContext!, activity);
        }

        public void OnStepFinished(StepFinishedEvent e)
        {
            if (e.StepContext == null || !_steps.TryGetValue(e.StepContext, out var activity)) return;
            _steps.Remove(e.StepContext);

            var status = e.StepContext.Status;
            activity.SetTag("reqnroll.step.status", status.ToString());
            if (IsFailure(status))
                RecordError(activity, status.ToString(), status == ScenarioExecutionStatus.TestError ? e.ScenarioContext?.TestError : null);
            Stop(activity, e.Timestamp);
        }

        // ---------------------------------------------------------------- hooks

        public void OnHookBindingStarted(HookBindingStartedEvent e)
        {
            var hook = e.HookBinding;
            if (hook == null) return;
            var contextManager = e.ContextManager;
            var parent = hook.HookType switch
            {
                HookType.BeforeTestRun or HookType.AfterTestRun => RunContext(),
                HookType.BeforeFeature or HookType.AfterFeature => FeatureContextOf(contextManager?.FeatureContext),
                HookType.BeforeStep or HookType.AfterStep when contextManager?.StepContext != null
                                                               && _steps.TryGetValue(contextManager.StepContext, out var step) => step.Context,
                _ => ScenarioContextOf(contextManager?.ScenarioContext, contextManager?.FeatureContext)
            };
            var method = hook.Method;
            var activity = Start($"{hook.HookType} {method?.Type?.Name}.{method?.Name}", parent, e.Timestamp,
            [
                new("reqnroll.hook.type", hook.HookType.ToString()),
                new("code.function.name", method?.Name),
                new("code.namespace", method?.Type?.FullName)
            ]);
            if (activity != null) Set(_hooksByContextManager, (object?)contextManager ?? NoContextManager, activity);
        }

        public void OnHookBindingFinished(HookBindingFinishedEvent e)
        {
            var key = (object?)e.ContextManager ?? NoContextManager;
            if (!_hooksByContextManager.TryGetValue(key, out var activity)) return;
            _hooksByContextManager.Remove(key);

            activity.SetTag("reqnroll.hook.status", e.HookStatus.ToString());
            if (e.HookException != null) RecordError(activity, e.HookException.Message, e.HookException);
            Stop(activity, e.Timestamp);
        }

        // ---------------------------------------------------------------- the binding invoker's view

        /// <summary>The span of the step or hook whose method is about to run on this context manager's thread.</summary>
        public Activity? SpanOf(IBinding binding, IContextManager contextManager)
        {
            if (binding is IStepDefinitionBinding)
                return contextManager.StepContext != null && _steps.TryGetValue(contextManager.StepContext, out var step) ? step : null;
            if (binding is IHookBinding)
                return _hooksByContextManager.TryGetValue(contextManager, out var hook) ? hook : null;
            return null;
        }

        // ---------------------------------------------------------------- helpers

        private static bool IsFailure(ScenarioExecutionStatus status) =>
            status is not (ScenarioExecutionStatus.OK or ScenarioExecutionStatus.Skipped);

        /// <summary>Starts a span under the given parent (a root span for <c>default</c>), never under whatever happens to
        /// be <see cref="Activity.Current"/>, and leaves <see cref="Activity.Current"/> as it was.</summary>
        private static Activity? Start(string name, ActivityContext parent, DateTime timestamp, IEnumerable<KeyValuePair<string, object?>> tags)
        {
            var current = Activity.Current;
            Activity.Current = null;
            try
            {
                return Source.StartActivity(name, ActivityKind.Internal, parent, tags, links: null,
                    startTime: new DateTimeOffset(timestamp.ToUniversalTime()));
            }
            finally
            {
                Activity.Current = current;
            }
        }

        private static void Stop(Activity activity, DateTime timestamp)
        {
            activity.SetEndTime(timestamp.ToUniversalTime());
            activity.Stop();
        }

        private static void RecordError(Activity activity, string description, Exception? exception)
        {
            activity.SetStatus(ActivityStatusCode.Error, description);
            if (exception == null) return;
            activity.AddEvent(new ActivityEvent("exception", tags: new ActivityTagsCollection
            {
                { "exception.type", exception.GetType().FullName },
                { "exception.message", exception.Message },
                { "exception.stacktrace", exception.ToString() }
            }));
        }

        private static void Set<TKey, TValue>(ConditionalWeakTable<TKey, TValue> table, TKey key, TValue value)
            where TKey : class where TValue : class
        {
            table.Remove(key);
            table.Add(key, value);
        }

        private static TracerProvider? BuildProvider(OpenTelemetrySection config)
        {
            var exporter = (config.Exporter ?? "otlp").Trim().ToLowerInvariant();
            if (exporter == "none") return null;
            if (exporter != "otlp" && exporter != "console")
                throw new InvalidOperationException($"openTelemetry.exporter is '{config.Exporter}'; use otlp, console or none.");

            var resource = ResourceBuilder.CreateDefault();
            var serviceName = config.ServiceName
                              ?? (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME")) ? "reqnroll-tests" : null);
            if (serviceName != null) resource.AddService(serviceName);

            var builder = Sdk.CreateTracerProviderBuilder()
                .SetResourceBuilder(resource)
                .AddSource(OhirokTracing.ActivitySourceName);
            foreach (var source in config.Sources ?? [])
                builder.AddSource(source);

            if (exporter == "console")
                builder.AddConsoleExporter();
            else
                builder.AddOtlpExporter(options =>
                {
                    if (!string.IsNullOrEmpty(config.Endpoint)) options.Endpoint = new Uri(config.Endpoint);
                    if (!string.IsNullOrEmpty(config.Protocol))
                        options.Protocol = config.Protocol!.Trim().ToLowerInvariant() switch
                        {
                            // Obsolete only in the OpenTelemetry build for .NET Framework, where OTLP/gRPC needs an
                            // HttpClientFactory; a .NET test project gets the modern build. The README says to use
                            // http/protobuf on .NET Framework.
#pragma warning disable CS0618
                            "grpc" => OtlpExportProtocol.Grpc,
#pragma warning restore CS0618
                            "http/protobuf" => OtlpExportProtocol.HttpProtobuf,
                            _ => throw new InvalidOperationException($"openTelemetry.protocol is '{config.Protocol}'; use grpc or http/protobuf.")
                        };
                });

            return builder.Build();
        }
    }
}
