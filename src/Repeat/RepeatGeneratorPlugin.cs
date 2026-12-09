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
                InterceptorRegistry.Register(args.ObjectContainer, new RepeatInterceptor());
        }
    }

    /// <summary>Turns <c>@repeat:N</c> into Examples blocks, before anything is generated.</summary>
    internal sealed class RepeatInterceptor : Ohirok.GenerationInterceptor.Core.GenerationInterceptor
    {
        public override int Order => RepeatConfig.Section.GenerationInterceptorOrder;

        public override Reqnroll.Parser.ReqnrollDocument TransformDocument(Reqnroll.Parser.ReqnrollDocument document)
        {
            var count = RepeatConfig.Section.DefaultCount;
            if (count < 1)
                throw new InvalidOperationException($"repeat.defaultCount must be a positive number, not {count}.");
            return new RepeatTransformation(count).Transform(document);
        }
    }
}
