using Ohirok.GenerationInterceptor.Contexts;
using Ohirok.GenerationInterceptor.Core;
using Ohirok.PluginChains.Common;
using Reqnroll.Generator.Plugins;
using Reqnroll.Infrastructure;
using Reqnroll.UnitTestProvider;

[assembly: GeneratorPlugin(typeof(Ohirok.Ignore.IgnoreGeneratorPlugin))]

namespace Ohirok.Ignore
{
    public sealed class IgnoreGeneratorPlugin : IGeneratorPlugin
    {
        public void Initialize(
            GeneratorPluginEvents generatorPluginEvents,
            GeneratorPluginParameters generatorPluginParameters,
            UnitTestProviderConfiguration unitTestProviderConfiguration)
        {
            PluginConfigProvider.Initialize(generatorPluginEvents);

            // The runner's generator plugin names the provider in its own Initialize, which may come after this one, so
            // the interceptor reads it when it generates a test method.
            generatorPluginEvents.CustomizeDependencies += (_, args) =>
                InterceptorRegistry.Register(args.ObjectContainer, new ScenarioIgnoreInterceptor(unitTestProviderConfiguration));
        }
    }

    /// <summary>Scenario aliases: <c>@ignore</c> added before generation, the reason put on the generated ignore attribute.</summary>
    internal sealed class ScenarioIgnoreInterceptor(UnitTestProviderConfiguration unitTestProviderConfiguration)
        : Ohirok.GenerationInterceptor.Core.GenerationInterceptor
    {
        public override int Order => IgnoreConfig.Section.GenerationInterceptorOrder;

        public override Reqnroll.Parser.ReqnrollDocument TransformDocument(Reqnroll.Parser.ReqnrollDocument document)
            => IgnoreConfig.ScenarioIgnore.Transform(document);

        public override void AfterScenarioMethod(in ScenarioMethodContext ctx)
        {
            var reason = IgnoreConfig.ScenarioIgnore.ReasonFor(ctx.ScenarioTags, ctx.RuleTags, ctx.Feature?.Tags);
            if (reason != null) ScenarioIgnore.SetReason(unitTestProviderConfiguration.UnitTestProvider, ctx.Method, reason);
        }
    }
}
