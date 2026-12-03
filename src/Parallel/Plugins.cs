using Ohirok.CustomBindings;
using Ohirok.GenerationInterceptor;
using Ohirok.GenerationInterceptor.Core;
using Ohirok.GenerationInterceptor.Fluent;
using Ohirok.PluginChains.Common;
using Ohirok.RuntimeMiddleware;
using Reqnroll.Bindings;
using Reqnroll.Events;
using Reqnroll.Generator.Plugins;
using Reqnroll.Infrastructure;
using Reqnroll.Parser;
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
                args.ObjectContainer.RegisterChainLink<ITestThreadExecutionEventPublisher, TestThreadExecutionEventPublisher, ParallelOutputBuffer>(order: 0);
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
        private const string BlockMarker = "parallelblock";
        private const string BlockEndMarker = "endparallel";

        public override int Order => 200;

        protected override IReadOnlyList<string> TagPrefixes => [];

        private const string Report = "await Ohirok.Parallel.Manager.ReportAsync(testRunner);";

        protected override void OnScenario(Ohirok.GenerationInterceptor.Fluent.ScenarioBlock scenario)
        {
            Mark(scenario.Steps);
            if (scenario.Steps.Count > 0)
                scenario.Steps.Last.InjectAfter(Report);
        }

        protected override void OnFeatureBackground(FeatureBackgroundBlock background) => Mark(background.Steps);

        protected override void OnRuleBackground(RuleBackgroundBlock background) => Mark(background.Steps);

        private static void Mark(StepBlockInfo steps)
        {
            // Like every step hashtag, #flushparallel belongs to the step under it: the report comes before that step.
            foreach (var step in steps.Where(s => s.HasHashtag(FlushMarker)))
                step.InjectBefore(Report);
            // A block runs from the step under #parallelblock to the end of its Given/When/Then block (And and But keep
            // it). #endparallel closes it earlier: like every closing hashtag, after the step above it.
            Reqnroll.Parser.ScenarioBlock? open = null;
            foreach (var step in steps.Where(_ => true))
            {
                var keywordBlock = ((ReqnrollStep)step.Step).ScenarioBlock;
                if (step.HasHashtag(BlockEndMarker) || keywordBlock != open)
                    open = null;
                if (step.HasHashtag(BlockMarker))
                {
                    open = keywordBlock;
                    // Two blocks next to each other do not run as one.
                    step.InjectBefore("await Ohirok.Parallel.Manager.WaitAsync(testRunner);");
                }

                if (open is null && !step.HasHashtag(Marker))
                    continue;

                // Retry keeps one retry state per scenario, so retries running at once would share it.
                if (step.HasHashtagStartingWith("retry"))
                    throw new InvalidOperationException(
                        $"Line {step.Line}: #retry on a parallel step is not supported. Poll or retry inside the step definition instead.");
                step.InjectBefore($"Ohirok.Parallel.Manager.MarkParallel(testRunner, {step.Line});", order: 1);
            }
        }
    }
}