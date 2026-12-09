using Reqnroll;

namespace ParallelTUnitSmoke.StepDefinitions;

[Binding]
public sealed class GroupSmokeSteps(ScenarioContext scenarioContext)
{
    static int _running;

    [When("the scenario holds its place for a moment")]
    public async Task HoldsItsPlace()
    {
        var peak = Interlocked.Increment(ref _running);
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(60);
            peak = Math.Max(peak, Volatile.Read(ref _running));
        }
        Interlocked.Decrement(ref _running);
        scenarioContext["peak"] = peak;
    }

    [Then("at most {int} scenarios of the group ran together")]
    public void RanTogether(int most)
    {
        var peak = (int)scenarioContext["peak"];
        if (peak > most)
            throw new InvalidOperationException($"Expected at most {most} scenarios at the same time, but {peak} ran together.");
    }
}
