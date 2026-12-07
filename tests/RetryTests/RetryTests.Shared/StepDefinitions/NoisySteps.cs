using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Retry.Attributes;
using Ohirok.Retry.Core;

namespace RetryTests.StepDefinitions
{
    /// <summary>Writes output from a step and its hooks, to show where the report puts it when the step is retried.</summary>
    [Binding]
    public sealed class NoisySteps(IReqnrollOutputHelper output, RetryTestSteps steps)
    {
        private int _try;

        [When(@"a noisy operation fails (\d+) times? <(\w+)>")]
        public void NoisyOperation(int times, string testId)
        {
            output.WriteLine($"try {++_try}: sending the request");
            if (_try <= times) output.EmbedWarning($"try {_try}: no answer");
            steps.OperationFails(times, testId);
            output.EmbedInfo($"try {_try}: answered");
        }

        [BeforeStep("noisy")]
        public void Before() => output.WriteLine("BeforeStep hook");

        [AfterStep("noisy")]
        public void After() => output.WriteLine("AfterStep hook");

        [BeforeRetryLoop("@noisy")]
        public void LoopStarts() => output.WriteLine("BeforeRetryLoop hook");

        [OnRetryDecision("@noisy")]
        public void Deciding(RetryContext retry) => output.WriteLine($"OnRetryDecision hook, attempt {retry.Attempt} failed");

        [AfterRetryLoop("@noisy")]
        public void LoopEnds() => output.WriteLine("AfterRetryLoop hook");

        [OnRetry("@noisy")]
        public void Restarting(RetryContext retry) => output.WriteLine($"OnRetry hook, after attempt {retry.Attempt}");
    }
}
