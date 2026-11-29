using Ohirok.HookFailure;
using Reqnroll;

namespace HookFailureTests.StepDefinitions.Negative;

public sealed class DatabaseDownException(string message) : Exception(message);

public sealed class ReportedException(string message) : Exception(message);

[Binding]
public sealed class Steps(IReqnrollOutputHelper output)
{
    [Given("a step that passes")]
    public void Passes() { }

    // Two of three fail: all three run; the last throws both errors.
    [AfterScenario("first_and_third_fail", Order = 1)]
    public void FirstFails()
    {
        output.WriteLine("first cleanup ran");
        throw new InvalidOperationException("first cleanup broke");
    }

    [AfterScenario("first_and_third_fail", Order = 2)]
    public void SecondPasses() => output.WriteLine("second cleanup ran");

    [AfterScenario("first_and_third_fail", Order = 3)]
    public void ThirdFails()
    {
        output.WriteLine("third cleanup ran");
        throw new InvalidOperationException("third cleanup broke");
    }

    // The middle one fails: the one after it still runs.
    [AfterScenario("middle_fails", Order = 1)]
    public void BeforeTheFailure() => output.WriteLine("cleanup before the failure ran");

    [AfterScenario("middle_fails", Order = 2)]
    public void MiddleFails() => throw new InvalidOperationException("middle cleanup broke");

    [AfterScenario("middle_fails", Order = 3)]
    public void AfterTheFailure() => output.WriteLine("cleanup after the failure ran");

    // Only the last one fails: as without the plugin.
    [AfterScenario("last_fails", Order = 1)]
    public void FirstOfLast() => output.WriteLine("cleanup before the last ran");

    [AfterScenario("last_fails", Order = 2)]
    public void LastFails() => throw new InvalidOperationException("last cleanup broke");

    // A decision hook stops the rest: a regular hook is skipped, a RunDespiteFailures one still runs.
    [AfterScenario("database_down", Order = 1)]
    public void DatabaseDown() => throw new DatabaseDownException("the database is down");

    [AfterScenario("database_down", Order = 2)]
    public void NeedsTheDatabase() => output.WriteLine("database cleanup ran");

    [AfterScenario("database_down", Order = 3), RunDespiteFailures]
    public void CloseBrowser() => output.WriteLine("browser closed");

    // A hook that depends on the earlier ones is skipped after a failure; an unrelated one runs.
    [AfterScenario("dependent_cleanup", Order = 1)]
    public void DeleteCustomer() => throw new InvalidOperationException("customer still referenced");

    [AfterScenario("dependent_cleanup", Order = 2), SkipAfterFailure]
    public void DeleteOrders() => output.WriteLine("dependent cleanup ran");

    [AfterScenario("dependent_cleanup", Order = 3)]
    public void DeleteFiles() => output.WriteLine("unrelated cleanup ran");

    // Two fail; the decision hook reports one of them, so only the other fails the test.
    [AfterScenario("one_reported", Order = 1)]
    public void ReportedFailure() => throw new ReportedException("known flaky cleanup broke");

    [AfterScenario("one_reported", Order = 2)]
    public void RealFailure() => throw new InvalidOperationException("real cleanup broke");
}

[Binding]
public sealed class Decisions
{
    [OnHookFailure("ex:DatabaseDownException")]
    public void StopWhenTheDatabaseIsDown(HookFailureContext failure) => failure.Stop();

    [OnHookFailure("ex:ReportedException")]
    public void ReportKnownFlakes(HookFailureContext failure) => failure.Report();
}
