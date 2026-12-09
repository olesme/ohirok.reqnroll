using System.Text.Json.Serialization;
using Ohirok.PluginChains.Common;

namespace Ohirok.Parallel
{
    /// <summary>The <c>parallel</c> section of <c>reqnroll.json</c>: how the parallelism tags of scenarios are carried out.</summary>
    public sealed class ParallelSection
    {
        /// <summary>The name of the group that holds the scenarios covered by <see cref="DefaultMax"/>.</summary>
        public const string DefaultGroup = "default";

        /// <summary><c>runner</c> (the default) expresses the tags with the attributes of the unit test provider;
        /// <c>gate</c> holds the scenario back at run time.</summary>
        [JsonPropertyName("mode")]
        public string Mode { get; set; } = "runner";

        /// <summary>Group name to the most scenarios of that group that run at a time.</summary>
        [JsonPropertyName("groups")]
        public Dictionary<string, int> Groups { get; set; } = [];

        /// <summary>Group name to patterns (regular expressions, case ignored) matched against the tags of a scenario, its
        /// rule and its feature, without the <c>@</c>: a scenario with a matching tag belongs to the group.</summary>
        [JsonPropertyName("rules")]
        public Dictionary<string, string[]> Rules { get; set; } = [];

        /// <summary>The most scenarios that run at a time among those no tag and no rule covers; 0 leaves them to the runner.</summary>
        [JsonPropertyName("defaultMax")]
        public int DefaultMax { get; set; }

        /// <summary>Order of the gate among the wrappers other plugins put around the test method (a lower order is the outer
        /// wrapper). By default it is outside Retry and XFail, so a retried run keeps its place.</summary>
        [JsonPropertyName("gateInterceptorOrder")]
        public int GateInterceptorOrder { get; set; } = -2_000_000;
    }

    internal static class ParallelConfig
    {
        // Not cached here: the generator builds several projects in one process, and PluginConfigProvider reloads
        // the section for each of them.
        public static ParallelSection Section => PluginConfigProvider.GetSection<ParallelSection>("parallel");
    }
}
