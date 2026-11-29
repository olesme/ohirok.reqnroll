using Reqnroll;

namespace HooksTests.StepDefinitions.Negative;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output)
{
    [Given("a step that passes")]
    public void Passes() { }

    // Two of three fail: all three run, the first error is the scenario's.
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
}
