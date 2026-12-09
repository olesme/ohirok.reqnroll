using Reqnroll;

namespace RepeatTests.StepDefinitions;

[Binding]
public class RepeatSteps(ScenarioContext scenarioContext)
{
    int Run => int.Parse(scenarioContext.ScenarioInfo.Arguments["Repeat"]?.ToString()
        ?? throw new InvalidOperationException("The Repeat argument is not set."));

    [Then(@"the run number is between (\d+) and (\d+)")]
    public void RunNumberIsBetween(int first, int last)
    {
        if (Run < first || Run > last)
            throw new InvalidOperationException($"Run {Run} is outside {first}..{last}.");
    }

    [Then(@"the step argument ""(.*)"" is the run number")]
    public void StepArgumentIsRunNumber(string argument)
    {
        if (argument != Run.ToString())
            throw new InvalidOperationException($"Step argument '{argument}' differs from the run number {Run}.");
    }

    [Then(@"the step argument ""(.*)"" is one of (.+)")]
    public void StepArgumentIsOneOf(string argument, string values)
    {
        if (!values.Split(',').Select(v => v.Trim()).Contains(argument))
            throw new InvalidOperationException($"'{argument}' is not one of {values}.");
    }
}
