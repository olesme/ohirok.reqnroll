using Ohirok.CustomBindings;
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
            CustomBindingsBootstrap.Setup(runtimePluginEvents);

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

    // The generated pieces: the mark before a #parallel step (a binding with [ParallelStep] needs none), the report after
    // the last step and before a #flushparallel step. Waiting between steps is the invoker's. Prototype: scenario steps only, not Background.
    internal sealed class ParallelGeneratorInterceptor : FluentInterceptor
    {
        private const string Marker = "parallel";
        private const string FlushMarker = "flushparallel";

        public override int Order => 200;

        protected override IReadOnlyList<string> TagPrefixes => [];

        protected override void OnScenario(ScenarioBlock scenario)
        {
            var steps = scenario.Steps;
            const string report = "await Ohirok.Parallel.Manager.ReportAsync(testRunner);";
            // Like every step hashtag, #flushparallel belongs to the step under it: the report comes before that step.
            foreach (var step in steps.Where(s => s.HasHashtag(FlushMarker)))
                step.InjectBefore(report);
            foreach (var step in steps.Where(s => s.HasHashtag(Marker)))
                step.InjectBefore($"Ohirok.Parallel.Manager.MarkParallel(testRunner, {Literal(step.Text)}, {step.Line});", order: 1);
            steps.Last.InjectAfter(report);
        }

        private static string Literal(string value)
            => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
}