using Reqnroll;

namespace HooksTests.StepDefinitions;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output)
{
    [Given("a step that passes")]
    public void Passes() { }

    [AfterScenario("cleanups_pass", Order = 1)]
    public void FirstCleanup() => output.WriteLine("first cleanup ran");

    [AfterScenario("cleanups_pass", Order = 2)]
    public void SecondCleanup() => output.WriteLine("second cleanup ran");
}
