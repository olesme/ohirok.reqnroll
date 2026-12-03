using Ohirok.GenerationInterceptor;
using Ohirok.GenerationInterceptor.Core;
using Ohirok.GenerationInterceptor.Fluent;
using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll.Bindings;
using Reqnroll.Generator.Plugins;
using Reqnroll.Infrastructure;
using Reqnroll.Plugins;
using Reqnroll.UnitTestProvider;

[assembly: RuntimePlugin(typeof(Ohirok.Parallel.ParallelRuntimePlugin))]
[assembly: GeneratorPlugin(typeof(Ohirok.Parallel.ParallelGeneratorPlugin))]

namespace Ohirok.Parallel
{
    public sealed class ParallelRuntimePlugin : IRuntimePlugin
    {
        public void Initialize(RuntimePluginEvents runtimePluginEvents, RuntimePluginParameters runtimePluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            // Lets Reqnroll find the generated join step without the user listing this assembly.
            runtimePluginEvents.ConfigurationDefaults += (_, args) =>
            {
                var assemblyName = typeof(ParallelRuntimePlugin).Assembly.GetName().Name;
                if (!args.ReqnrollConfiguration.AdditionalStepAssemblies.Contains(assemblyName))
                    args.ReqnrollConfiguration.AdditionalStepAssemblies.Add(assemblyName);
            };

            runtimePluginEvents.CustomizeTestThreadDependencies += (_, args) =>
            {
                // The outermost link: whatever else wraps a step (retry, soft assert) runs inside the deferred call.
                args.ObjectContainer.RegisterChainLink<IAsyncBindingInvoker, BindingInvoker, ParallelBindingInvoker>(order: -2000);
            };
            // BindingInvoker takes its delegate invoker from the global container, so this link is registered there.
            runtimePluginEvents.CustomizeGlobalDependencies += (_, args) =>
                args.ObjectContainer.RegisterChainLink<IBindingDelegateInvoker, BindingDelegateInvoker, ParallelDelegateInvoker>(order: 0);
        }
    }

    public sealed class ParallelGeneratorPlugin : IGeneratorPlugin
    {
        public void Initialize(GeneratorPluginEvents generatorPluginEvents, GeneratorPluginParameters generatorPluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(generatorPluginEvents);
            generatorPluginEvents.CustomizeDependencies += (_, args) =>
                InterceptorRegistry.Register(args.ObjectContainer, new ParallelGeneratorInterceptor());
        }
    }

    // Adjacent #parallel steps are a group. The group is joined before the next step without the marker, or after the
    // last step. Prototype: scenario steps only, not Background.
    internal sealed class ParallelGeneratorInterceptor : FluentInterceptor
    {
        private const string Marker = "parallel";

        public override int Order => 200;

        protected override IReadOnlyList<string> TagPrefixes => [Marker];

        protected override void OnScenario(ScenarioBlock scenario)
        {
            var steps = scenario.Steps;
            var inGroup = false;
            for (var i = 0; i < steps.Count; i++)
            {
                var step = steps[i];
                var parallel = step.HasHashtag(Marker);
                if (parallel)
                    step.InjectBefore($"Ohirok.Parallel.Manager.MarkParallel(testRunner, {Literal(step.Text)}, {step.Line});");
                else if (inGroup)
                    step.InjectBefore("await Ohirok.Parallel.Manager.JoinAsync(testRunner);");
                inGroup = parallel;
            }
            if (inGroup)
                steps.Last.InjectAfter("await Ohirok.Parallel.Manager.JoinAsync(testRunner);");
        }

        private static string Literal(string value)
            => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}
