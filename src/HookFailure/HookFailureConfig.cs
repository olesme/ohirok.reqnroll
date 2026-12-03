using System.Text.Json.Serialization;
using Ohirok.PluginChains.Common;
using Reqnroll.Bindings;

namespace Ohirok.HookFailure
{
    /// <summary>What happens when a hook of one kind fails.</summary>
    public sealed class HookFailurePolicy
    {
        /// <summary><c>continue</c>: the hooks after it still run; <c>stop</c>: they do not, as in Reqnroll (except
        /// those marked <see cref="RunDespiteFailuresAttribute"/>).</summary>
        [JsonPropertyName("afterFailure")]
        public string AfterFailure { get; set; } = "continue";

        /// <summary><c>fail</c>: the test fails with the hooks' errors, as in Reqnroll; <c>report</c>: it does not, and the
        /// failures are reported as issues (the Ohirok report shows a passed scenario as passed with warnings).</summary>
        [JsonPropertyName("result")]
        public string Result { get; set; } = "fail";
    }

    /// <summary>The <c>hookFailure</c> section of <c>reqnroll.json</c>.</summary>
    public sealed class HookFailureSection
    {
        [JsonPropertyName("afterScenario")]
        public HookFailurePolicy AfterScenario { get; set; } = new();

        [JsonPropertyName("afterFeature")]
        public HookFailurePolicy AfterFeature { get; set; } = new();

        [JsonPropertyName("afterTestRun")]
        public HookFailurePolicy AfterTestRun { get; set; } = new();

        /// <summary>Position in the binding-invoker chain; the highest order is closest to the hook, so the link sees the
        /// hook's own exception before other plugins' links do.</summary>
        [JsonPropertyName("bindingInvokerOrder")]
        public int BindingInvokerOrder { get; set; } = 4000;
    }

    internal static class HookFailureConfig
    {
        public static HookFailureSection Section => PluginConfigProvider.GetSection<HookFailureSection>("hookFailure");

        /// <summary>The policy for a hook type, or null for the hook types the plugin leaves to Reqnroll.</summary>
        public static HookFailurePolicy? PolicyFor(HookType hookType) => hookType switch
        {
            HookType.AfterScenario => Section.AfterScenario,
            HookType.AfterFeature => Section.AfterFeature,
            HookType.AfterTestRun => Section.AfterTestRun,
            _ => null
        };

        public static bool Stops(HookFailurePolicy policy) => Is(policy.AfterFailure, "stop", "continue", "afterFailure");

        public static bool Reports(HookFailurePolicy policy) => Is(policy.Result, "report", "fail", "result");

        private static bool Is(string? value, string yes, string no, string key)
        {
            var v = (value ?? no).Trim().ToLowerInvariant();
            if (v == yes) return true;
            if (v == no) return false;
            throw new InvalidOperationException($"hookFailure: '{key}' is '{value}'; use {no} or {yes}.");
        }
    }
}
