using Reqnroll;
using Reqnroll.Bindings;

namespace Ohirok.HookFailure
{
    /// <summary>A failed hook, given to <see cref="OnHookFailureAttribute"/> hooks to decide what follows. It starts with
    /// the configured policy; the last decision wins.</summary>
    public sealed class HookFailureContext
    {
        internal HookFailureContext(HookType hookType, string hook, Exception exception, ScenarioContext? scenarioContext,
            FeatureContext? featureContext, bool stopRemaining, bool report)
        {
            HookType = hookType;
            Hook = hook;
            Exception = exception;
            ScenarioContext = scenarioContext;
            FeatureContext = featureContext;
            StopsRemaining = stopRemaining;
            Reports = report;
        }

        /// <summary><c>AfterScenario</c>, <c>AfterFeature</c> or <c>AfterTestRun</c>.</summary>
        public HookType HookType { get; }

        /// <summary>The hook method, as <c>Class.Method</c>.</summary>
        public string Hook { get; }

        public Exception Exception { get; }

        /// <summary>The scenario, for an <c>[AfterScenario]</c> hook.</summary>
        public ScenarioContext? ScenarioContext { get; }

        /// <summary>The feature, for <c>[AfterScenario]</c> and <c>[AfterFeature]</c> hooks.</summary>
        public FeatureContext? FeatureContext { get; }

        /// <summary>Whether the hooks after this one are skipped (those marked <see cref="RunDespiteFailuresAttribute"/>
        /// still run).</summary>
        public bool StopsRemaining { get; private set; }

        /// <summary>Whether this failure is reported as an issue instead of failing the test.</summary>
        public bool Reports { get; private set; }

        /// <summary>The hooks after this one still run.</summary>
        public void Continue() => StopsRemaining = false;

        /// <summary>The hooks after this one are skipped, except those marked <see cref="RunDespiteFailuresAttribute"/>.</summary>
        public void Stop() => StopsRemaining = true;

        /// <summary>This failure fails the test.</summary>
        public void Fail() => Reports = false;

        /// <summary>This failure is reported as an issue and does not fail the test.</summary>
        public void Report() => Reports = true;
    }
}
