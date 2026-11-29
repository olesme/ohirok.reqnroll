using Reqnroll;

namespace HookFailureTests.StepDefinitions;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output)
{
    [Given("a step that passes")]
    public void Passes() { }

    [AfterScenario("reported_by_config", Order = 1)]
    public void ReportedFailure() => throw new InvalidOperationException("reported cleanup broke");

    [AfterScenario("reported_by_config", Order = 2)]
    public void AfterTheReportedFailure() => output.WriteLine("cleanup after the reported failure ran");

    [AfterScenario("cleanups_pass", Order = 1)]
    public void FirstCleanup() => output.WriteLine("first cleanup ran");

    [AfterScenario("cleanups_pass", Order = 2)]
    public void SecondCleanup() => output.WriteLine("second cleanup ran");
}
