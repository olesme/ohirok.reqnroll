using Ohirok.CustomBindings;
using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll.Bindings;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.HookFailure.HookFailureRuntimePlugin))]

namespace Ohirok.HookFailure
{
    /// <summary>A binding-invoker chain link on every test thread, and discovery of the <see cref="OnHookFailureAttribute"/> hooks.</summary>
    public sealed class HookFailureRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(
            RuntimePluginEvents runtimePluginEvents,
            RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(runtimePluginEvents);
            CustomBindingsBootstrap.Setup(runtimePluginEvents);

            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
                args.ObjectContainer.RegisterChainLink<IAsyncBindingInvoker, BindingInvoker, HookFailureBindingInvoker>(
                    order: HookFailureConfig.Section.BindingInvokerOrder);
        }
    }
}
