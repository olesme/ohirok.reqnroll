using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll.Bindings;
using Reqnroll.Events;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Telemetry.OpenTelemetryRuntimePlugin))]

namespace Ohirok.Telemetry
{
    /// <summary>One <see cref="ReqnrollTracing"/> per run, fed by every test thread's events; on each thread, a binding
    /// invoker link that makes the running step's or hook's span current.</summary>
    public sealed class OpenTelemetryRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(runtimePluginEvents);

            runtimePluginEvents.CustomizeGlobalDependencies += (_, args) =>
                args.ObjectContainer.RegisterFactoryAs<ReqnrollTracing>(_ => new ReqnrollTracing(OpenTelemetryConfig.Section));

            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
            {
                args.ObjectContainer.RegisterChainLink<IAsyncBindingInvoker, BindingInvoker, TracingBindingInvoker>(
                    order: OpenTelemetryConfig.Section.BindingInvokerOrder);

                var tracing = args.ObjectContainer.Resolve<ReqnrollTracing>();
                var events = args.ObjectContainer.Resolve<ITestThreadExecutionEventPublisher>();
                events.AddHandler<TestRunStartedEvent>(tracing.OnTestRunStarted);
                events.AddHandler<TestRunFinishedEvent>(tracing.OnTestRunFinished);
                events.AddHandler<FeatureStartedEvent>(tracing.OnFeatureStarted);
                events.AddHandler<FeatureFinishedEvent>(tracing.OnFeatureFinished);
                events.AddHandler<ScenarioStartedEvent>(tracing.OnScenarioStarted);
                events.AddHandler<ScenarioFinishedEvent>(tracing.OnScenarioFinished);
                events.AddHandler<StepStartedEvent>(tracing.OnStepStarted);
                events.AddHandler<StepFinishedEvent>(tracing.OnStepFinished);
                events.AddHandler<HookBindingStartedEvent>(tracing.OnHookBindingStarted);
                events.AddHandler<HookBindingFinishedEvent>(tracing.OnHookBindingFinished);
            };
        }
    }
}
