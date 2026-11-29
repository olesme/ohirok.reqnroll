using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Ignore.IgnoreRuntimePlugin))]

namespace Ohirok.Ignore
{
    /// <summary>Step side: skipping a step at run time (scenarios are ignored at generation time, by the generator plugin).</summary>
    public sealed class IgnoreRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(runtimePluginEvents);

            // Test-thread level: the chain wraps whatever IAsyncBindingInvoker the global container holds.
            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
                args.ObjectContainer.RegisterChainLink<IAsyncBindingInvoker, BindingInvoker, IgnoreStepBindingInvoker>(
                    order: IgnoreConfig.Section.BindingInvokerOrder);

            runtimePluginEvents.CustomizeScenarioDependencies += (_, args) =>
                args.ObjectContainer.RegisterFactoryAs<StepIgnore>(c => new StepIgnore(c.Resolve<ScenarioContext>()));
        }
    }
}
