using Ohirok.PluginChains.Common;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.RuntimeMiddleware;
using Reqnroll.Bindings;
using Reqnroll;
using Reqnroll.Bindings.Discovery;
using Reqnroll.Events;
using Reqnroll.Infrastructure;
using Reqnroll.Plugins;

namespace Ohirok.CustomBindings
{
    public static class CustomBindingsBootstrap
    {
        public static void Setup(RuntimePluginEvents runtimePluginEvents)
        {
            PluginConfigProvider.Initialize(runtimePluginEvents);

            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
                args.ObjectContainer.RegisterChainLinkIfNotExists<IReqnrollOutputHelper, ReqnrollOutputHelper,
                    OutputChainLink>(order: 0);

            // Subscribed before the first scenario's hooks, when every test-thread registration is already in place.
            runtimePluginEvents.CustomizeScenarioDependencies += (_, args) =>
                OpenBindings.Of(args.ObjectContainer.Resolve<ITestThreadExecutionEventPublisher>());

            runtimePluginEvents.CustomizeGlobalDependencies += (_, args) =>
            {
                var container = args.ObjectContainer;

                if (!container.IsRegistered<CustomBindingRegistry>())
                    container.RegisterInstanceAs(new CustomBindingRegistry());

                if (!container.IsRegistered<ICustomBindingProvider>())
                {
                    var registry = container.Resolve<CustomBindingRegistry>();
                    container.RegisterInstanceAs<ICustomBindingProvider>(new CustomBindingProvider(registry));
                }

                container.RegisterChainLinkIfNotExists<IRuntimeBindingSourceProcessor,
                    RuntimeBindingSourceProcessor,
                    CustomBindingSourceProcessor>(order: 0);

                DeferredOutput.RegisterFlushHook(container);

                // Reqnroll's BindingInvoker takes its delegate invoker from the global container.
                container.RegisterChainLinkIfNotExists<IBindingDelegateInvoker, BindingDelegateInvoker,
                    CallLocalDelegateInvoker>(order: 1000);
            };
        }
    }
}
