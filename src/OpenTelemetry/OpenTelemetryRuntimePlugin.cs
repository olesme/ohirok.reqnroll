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
                events.AddHandler<TestRunStartedEvent>(e => Handle(() => tracing.OnTestRunStarted(e)));
                events.AddHandler<TestRunFinishedEvent>(e => Handle(() => tracing.OnTestRunFinished(e)));
                events.AddHandler<FeatureStartedEvent>(e => Handle(() => tracing.OnFeatureStarted(e)));
                events.AddHandler<FeatureFinishedEvent>(e => Handle(() => tracing.OnFeatureFinished(e)));
                events.AddHandler<ScenarioStartedEvent>(e => Handle(() => tracing.OnScenarioStarted(e)));
                events.AddHandler<ScenarioFinishedEvent>(e => Handle(() => tracing.OnScenarioFinished(e)));
                events.AddHandler<StepStartedEvent>(e => Handle(() => tracing.OnStepStarted(e)));
                events.AddHandler<StepFinishedEvent>(e => Handle(() => tracing.OnStepFinished(e)));
                events.AddHandler<HookBindingStartedEvent>(e => Handle(() => tracing.OnHookBindingStarted(e)));
                events.AddHandler<HookBindingFinishedEvent>(e => Handle(() => tracing.OnHookBindingFinished(e)));
            };
        }

        private static Task Handle(Action action)
        {
            action();
            return Task.CompletedTask;
        }
    }
}
