using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Ignore.IgnoreRuntimePlugin))]

namespace Ohirok.Ignore
{
    /// <summary>Run-time side: skipping a step, and the reason on Reqnroll's run-time skip of an aliased scenario (scenarios are ignored at generation time, by the generator plugin).</summary>
    public sealed class IgnoreRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(runtimePluginEvents);

            // Test-thread level: each chain wraps what the global container holds (Reqnroll's or another plugin's binding
            // invoker; the runner's IUnitTestRuntimeProvider, which Reqnroll always registers there).
            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
            {
                args.ObjectContainer.RegisterChainLink<IAsyncBindingInvoker, BindingInvoker, IgnoreStepBindingInvoker>(
                    order: IgnoreConfig.Section.BindingInvokerOrder);
                args.ObjectContainer.RegisterChainLink<IUnitTestRuntimeProvider, IgnoreReasonRuntimeProvider, IgnoreReasonRuntimeProvider>();
            };

            runtimePluginEvents.CustomizeScenarioDependencies += (_, args) =>
                args.ObjectContainer.RegisterFactoryAs<StepIgnore>(c => new StepIgnore(c.Resolve<ScenarioContext>()));
        }
    }
}
