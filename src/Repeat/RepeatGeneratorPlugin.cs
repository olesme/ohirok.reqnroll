using Ohirok.GenerationInterceptor.Contexts;
using Ohirok.GenerationInterceptor.Core;
using Ohirok.PluginChains.Common;
using Reqnroll.Generator.Plugins;
using Reqnroll.Infrastructure;
using Reqnroll.UnitTestProvider;

[assembly: GeneratorPlugin(typeof(Ohirok.Repeat.RepeatGeneratorPlugin))]

namespace Ohirok.Repeat
{
    public sealed class RepeatGeneratorPlugin : IGeneratorPlugin
    {
        public void Initialize(
            GeneratorPluginEvents generatorPluginEvents,
            GeneratorPluginParameters generatorPluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(generatorPluginEvents);

            generatorPluginEvents.CustomizeDependencies += (_, args) =>
            {
                InterceptorRegistry.Register(args.ObjectContainer, new RepeatInterceptor());
                InterceptorRegistry.Register(args.ObjectContainer, new RepeatGateInterceptor());
            };
        }
    }

    /// <summary>Turns <c>@repeat:N</c> into Examples blocks, before anything is generated.</summary>
    internal sealed class RepeatInterceptor : Ohirok.GenerationInterceptor.Core.GenerationInterceptor
    {
        public override int Order => RepeatConfig.Section.GenerationInterceptorOrder;

        public override Reqnroll.Parser.ReqnrollDocument TransformDocument(Reqnroll.Parser.ReqnrollDocument document)
            => new RepeatTransformation().Transform(document);
    }

    /// <summary>
    /// Wraps the generated test method of a scenario whose repeat tag names a limit (<c>:sequential</c>, <c>:parallel:K</c>)
    /// in <see cref="Manager.GateAsync"/>. Outermost of the plugins' wrappers (lowest order), so a retried run keeps its place.
    /// </summary>
    internal sealed class RepeatGateInterceptor : Ohirok.GenerationInterceptor.Core.GenerationInterceptor
    {
        const string WrapKey = "__ohirokRepeatGateWrap__";

        public override int Order => RepeatConfig.Section.GateInterceptorOrder;

        public override void BeforeScenarioMethod(in ScenarioMethodContext ctx)
        {
            var limit = ctx.Examples
                .SelectMany(e => e.Tags ?? [])
                .Where(t => RepeatTag.IsRepeat(t.Name))
                .Select(t => RepeatTag.TryParse(t.Name, out var spec, out _) ? spec!.Limit : null)
                .FirstOrDefault(l => l != null);
            if (limit == null) return;

            // One gate for all runs of the scenario: its test class and line identify it.
            var key = $"{ctx.GenCtx.TestClass.Name}:{ctx.Scenario?.Location.Line ?? ctx.ScenarioOutline?.Location.Line}";
            ctx.GenCtx.CustomData[WrapKey] = true;
            ctx.Add($"await Ohirok.Repeat.Manager.GateAsync(testRunner, \"{key}\", {limit}, async () =>\n{{");
        }

        public override void AfterScenarioMethod(in ScenarioMethodContext ctx)
        {
            if (ctx.GenCtx.CustomData.Remove(WrapKey))
                ctx.Add("});");
        }
    }
}
