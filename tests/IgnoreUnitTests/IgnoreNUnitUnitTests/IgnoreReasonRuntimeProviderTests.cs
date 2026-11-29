using NUnit.Framework;
using Ohirok.Ignore;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace IgnoreNUnitUnitTests;

/// <summary>
/// Reqnroll's run-time skip path (<c>SkipScenarioAsync</c>, then <c>IUnitTestRuntimeProvider.TestIgnore</c>), which none of
/// Reqnroll's four runners takes because they ignore statically, so the runner suites cannot show it.
/// </summary>
public class IgnoreReasonRuntimeProviderTests
{
    static readonly ScenarioIgnore Aliases = new(new Dictionary<string, string>
    {
        ["@ignore:bug"] = "Known product defect",
        ["wip"] = "Work in progress",
    });

    sealed class RecordingProvider : IUnitTestRuntimeProvider
    {
        public List<string> Calls { get; } = [];
        public void TestPending(string message) => Calls.Add($"pending: {message}");
        public void TestInconclusive(string message) => Calls.Add($"inconclusive: {message}");
        public void TestIgnore(string message) => Calls.Add($"ignore: {message}");
        public ScenarioExecutionStatus? DetectExecutionStatus(Exception exception) => ScenarioExecutionStatus.Skipped;
    }

    [Test]
    public void Reqnrolls_skip_of_an_aliased_scenario_gets_the_alias_reason()
    {
        var reason = IgnoreReasonRuntimeProvider.SkipReason(ScenarioExecutionStatus.Skipped, null,
            ["ignore:bug", "ignore"], [], [], Aliases);

        Assert.That(reason, Is.EqualTo("Known product defect"));
    }

    [Test]
    public void The_most_specific_alias_gives_the_reason()
    {
        var reason = IgnoreReasonRuntimeProvider.SkipReason(ScenarioExecutionStatus.Skipped, null,
            ["ignore:bug"], ["wip"], ["wip"], Aliases);

        Assert.That(reason, Is.EqualTo("Known product defect"));
    }

    [Test]
    public void Without_an_alias_or_outside_Reqnrolls_skip_there_is_no_reason()
    {
        Assert.Multiple(() =>
        {
            Assert.That(IgnoreReasonRuntimeProvider.SkipReason(ScenarioExecutionStatus.Skipped, null, ["ignore"], [], [], Aliases),
                Is.Null, "plain @ignore keeps Reqnroll's text");
            Assert.That(IgnoreReasonRuntimeProvider.SkipReason(ScenarioExecutionStatus.TestError, null, ["ignore:bug"], [], [], Aliases),
                Is.Null, "not a skip");
            Assert.That(IgnoreReasonRuntimeProvider.SkipReason(ScenarioExecutionStatus.Skipped, new Exception("x"), ["ignore:bug"], [], [], Aliases),
                Is.Null, "skipped by an error of its own (an ignore or inconclusive exception), not by Reqnroll");
        });
    }

    [Test]
    public void The_link_passes_the_reason_to_the_runner_and_everything_else_through()
    {
        var runner = new RecordingProvider();
        var withReason = new IgnoreReasonRuntimeProvider(runner, () => "Known product defect");
        var without = new IgnoreReasonRuntimeProvider(runner, () => null);

        withReason.TestIgnore("The scenario has been skipped.");
        without.TestIgnore("The scenario has been skipped.");
        withReason.TestPending("p");
        withReason.TestInconclusive("i");

        Assert.Multiple(() =>
        {
            Assert.That(runner.Calls, Is.EqualTo(new[]
            {
                "ignore: Known product defect",
                "ignore: The scenario has been skipped.",
                "pending: p",
                "inconclusive: i",
            }));
            Assert.That(withReason.DetectExecutionStatus(new Exception()), Is.EqualTo(ScenarioExecutionStatus.Skipped));
        });
    }
}
