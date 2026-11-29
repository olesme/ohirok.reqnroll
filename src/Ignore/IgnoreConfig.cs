using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Ohirok.PluginChains.Common;

namespace Ohirok.Ignore
{
    /// <summary>The <c>ignore</c> section of <c>reqnroll.json</c>.</summary>
    public sealed class IgnoreSection
    {
        /// <summary>Tag that ignores scenarios like <c>@ignore</c>, and the reason shown for it: on a scenario, a rule or a
        /// feature, <c>"@ignore:bug": "Known product defect"</c> skips the scenarios it covers with that reason.</summary>
        [JsonPropertyName("tags")]
        public Dictionary<string, string> Tags { get; set; } = [];

        /// <summary>Step hashtag that skips a step like <c>#ignore</c>, and the reason shown for it:
        /// <c>"#ignore:bug": "Known product defect"</c>.</summary>
        [JsonPropertyName("hashtags")]
        public Dictionary<string, string> Hashtags { get; set; } = [];

        /// <summary>Show a skipped step as Skipped in the report instead of keeping the status the runner gave it.</summary>
        [JsonPropertyName("markSkippedInReport")]
        public bool MarkSkippedInReport { get; set; }

        [JsonPropertyName("bindingInvokerOrder")]
        public int BindingInvokerOrder { get; set; } = 1000;

        [JsonPropertyName("generationInterceptorOrder")]
        public int GenerationInterceptorOrder { get; set; } = 600;
    }

    internal static class IgnoreConfig
    {
        private static readonly ConditionalWeakTable<IgnoreSection, ScenarioIgnore> _scenarioIgnore = new();

        // Not cached here: the generator builds several projects in one process, and PluginConfigProvider reloads
        // the section for each of them.
        public static IgnoreSection Section => PluginConfigProvider.GetSection<IgnoreSection>("ignore");

        public static ScenarioIgnore ScenarioIgnore => _scenarioIgnore.GetValue(Section, section => new ScenarioIgnore(section.Tags));
    }
}
