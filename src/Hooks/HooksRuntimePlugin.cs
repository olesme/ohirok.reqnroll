using Reqnroll.Infrastructure;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Hooks.HooksRuntimePlugin))]

namespace Ohirok.Hooks
{
    /// <summary>Installs <see cref="RunAllAfterScenarioHooksEngine"/> in place of Reqnroll's execution engine, on every test
    /// thread. The engine's hook loop is not reachable through <see cref="ITestExecutionEngine"/>, so it cannot be a chain
    /// link: the registration replaces Reqnroll's default, and excludes another plugin that replaces the engine.</summary>
    public sealed class HooksRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
                args.ObjectContainer.RegisterTypeAs<RunAllAfterScenarioHooksEngine, ITestExecutionEngine>();
        }
    }
}
