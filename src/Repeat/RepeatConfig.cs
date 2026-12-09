using System.Text.Json.Serialization;
using Ohirok.PluginChains.Common;

namespace Ohirok.Repeat
{
    /// <summary>The <c>repeat</c> section of <c>reqnroll.json</c>.</summary>
    public sealed class RepeatSection
    {
        /// <summary>Order among the document hooks of other SDK plugins (ascending, each sees the previous one's result).
        /// After Ohirok.Variants (1000) by default, so every variant is repeated.</summary>
        [JsonPropertyName("generationInterceptorOrder")]
        public int GenerationInterceptorOrder { get; set; } = 2000;
    }

    internal static class RepeatConfig
    {
        // Not cached here: the generator builds several projects in one process, and PluginConfigProvider reloads
        // the section for each of them.
        public static RepeatSection Section => PluginConfigProvider.GetSection<RepeatSection>("repeat");
    }
}
