using Reqnroll;
using Reqnroll.Infrastructure;
using Reqnroll.UnitTestProvider;

namespace Ohirok.Ignore
{
    /// <summary>
    /// Reqnroll's run-time path for ignored scenarios, with the alias's reason. Besides the ignore attribute, Reqnroll's
    /// generated code skips a scenario with <c>@ignore</c> at run time (<c>SkipScenarioAsync</c>), for a runner provider
    /// that cannot ignore a test statically; the test then ends through <see cref="IUnitTestRuntimeProvider.TestIgnore"/>
    /// with a fixed text. For a scenario an alias covers, this link passes the alias's reason instead. Every runner
    /// provider implements the interface, so this does not depend on the runner. Any other call goes through unchanged.
    /// </summary>
    public sealed class IgnoreReasonRuntimeProvider : IUnitTestRuntimeProvider
    {
        private readonly IUnitTestRuntimeProvider _inner;
        private readonly Func<string?> _currentSkipReason;

        public IgnoreReasonRuntimeProvider(IUnitTestRuntimeProvider inner, IContextManager contextManager)
            : this(inner, () => SkipReason(contextManager.ScenarioContext, contextManager.FeatureContext)) { }

        internal IgnoreReasonRuntimeProvider(IUnitTestRuntimeProvider inner, Func<string?> currentSkipReason)
        {
            _inner = inner;
            _currentSkipReason = currentSkipReason;
        }

        public void TestIgnore(string message) => _inner.TestIgnore(_currentSkipReason() ?? message);

        public void TestPending(string message) => _inner.TestPending(message);

        public void TestInconclusive(string message) => _inner.TestInconclusive(message);

        public ScenarioExecutionStatus? DetectExecutionStatus(Exception exception) => _inner.DetectExecutionStatus(exception);

        /// <summary>The alias reason when the scenario is being skipped by Reqnroll (Skipped, with no error: the state
        /// <c>SkipScenarioAsync</c> leaves), otherwise null.</summary>
        static string? SkipReason(ScenarioContext? scenario, FeatureContext? feature) =>
            scenario == null ? null : SkipReason(scenario.ScenarioExecutionStatus, scenario.TestError,
                scenario.ScenarioInfo?.Tags, scenario.RuleInfo?.Tags, feature?.FeatureInfo?.Tags, IgnoreConfig.ScenarioIgnore);

        internal static string? SkipReason(ScenarioExecutionStatus status, Exception? testError,
            string[]? scenarioTags, string[]? ruleTags, string[]? featureTags, ScenarioIgnore aliases) =>
            status == ScenarioExecutionStatus.Skipped && testError == null
                ? aliases.ReasonFor(scenarioTags, ruleTags, featureTags)
                : null;
    }
}
