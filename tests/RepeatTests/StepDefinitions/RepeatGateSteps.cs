using System.Collections.Concurrent;
using Ohirok.Repeat;
using Reqnroll;

namespace RepeatTests.StepDefinitions;

[Binding]
public class RepeatGateSteps(ScenarioContext scenarioContext)
{
    static readonly ConcurrentDictionary<string, int> Active = new();

    int? Limit()
    {
        var tag = (scenarioContext.ScenarioInfo.CombinedTags ?? scenarioContext.ScenarioInfo.Tags).FirstOrDefault(RepeatTag.IsRepeat);
        return tag != null && RepeatTag.TryParse(tag, out var spec, out _) ? spec!.Limit : null;
    }

    [BeforeScenario]
    public void Enter()
    {
        if (Limit() is not { } limit) return;
        var active = Active.AddOrUpdate(scenarioContext.ScenarioInfo.Title, 1, (_, n) => n + 1);
        if (active > limit)
            throw new InvalidOperationException($"{active} runs are active at once, the tag allows {limit}.");
    }

    [AfterScenario]
    public async Task Leave()
    {
        if (Limit() == null) return;
        // The window stays open a moment after the last step, so a run that started too early is caught.
        await Task.Delay(30);
        Active.AddOrUpdate(scenarioContext.ScenarioInfo.Title, 0, (_, n) => n - 1);
    }

    [When("the run takes a moment")]
    public Task RunTakesAMoment() => Task.Delay(80);

    [Then("no more runs are active than the tag allows")]
    public void NoMoreRunsThanAllowed()
    {
        var limit = Limit() ?? throw new InvalidOperationException("The scenario has no limit in its tag.");
        var active = Active.GetValueOrDefault(scenarioContext.ScenarioInfo.Title);
        if (active > limit) throw new InvalidOperationException($"{active} runs are active at once, the tag allows {limit}.");
    }
}
