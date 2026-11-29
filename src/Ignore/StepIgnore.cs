using Ohirok.StepHashtags.ReqnrollPlugin;
using Reqnroll;

namespace Ohirok.Ignore
{
    /// <summary>
    /// Whether the current step is skipped, and why. One per scenario, resolved from the scenario container. A step is
    /// skipped when <see cref="Skip"/> was called for it, when it has a configured hashtag alias (<c>#ignore:bug</c>), or
    /// when it has <c>#ignore</c>.
    /// </summary>
    public sealed class StepIgnore(ScenarioContext scenarioContext)
    {
        private string? _reason;

        /// <summary>Skips the next step that runs, with this reason. Call it from a <c>[BeforeStep]</c> hook or an event
        /// handler; it applies to that one step only.</summary>
        public void Skip(string reason) =>
            _reason = string.IsNullOrWhiteSpace(reason) ? throw new ArgumentException("A skipped step needs a reason.", nameof(reason)) : reason;

        /// <summary>Whether the current step is skipped, and the reason.</summary>
        public bool ShouldSkip(out string reason)
        {
            if (_reason != null)
            {
                reason = _reason;
                return true;
            }

            var hashtags = Hashtags;
            foreach (var alias in IgnoreConfig.Section.Hashtags)
            {
                var name = alias.Key.Trim().TrimStart('#');
                if (name.Length > 0 && hashtags.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    reason = string.IsNullOrWhiteSpace(alias.Value) ? name : alias.Value.Trim();
                    return true;
                }
            }
            if (hashtags.Contains("ignore", StringComparer.OrdinalIgnoreCase))
            {
                reason = "#ignore";
                return true;
            }

            reason = "";
            return false;
        }

        public bool ShouldSkip() => ShouldSkip(out _);

        internal string[] Hashtags => scenarioContext.GetStepHashtags();

        /// <summary>Called once the step was handled: a reason given with <see cref="Skip"/> applied to that step only.</summary>
        internal void StepDone() => _reason = null;
    }
}
