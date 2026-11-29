using System.Reflection;
using System.Text.RegularExpressions;
using Ohirok.Ignore;
using Ohirok.StepHashtags.ReqnrollPlugin;
using Reqnroll;

namespace IgnoreTests.StepDefinitions;

[Binding]
public class IgnoreSteps(ScenarioContext scenarioContext)
{
    [When(@"this step must not run(.*)")]
    public void MustNotRun(string _) => throw new InvalidOperationException("A scenario that should be skipped ran.");

    [Then("this scenario ran")]
    [When("this step runs")]
    public void Ran() { }

    private const string ReasonsKey = "skip reasons";

    // Your own skip logic: a step with #local-only is skipped, with a reason.
    [BeforeStep(Order = 0)]
    public void SkipLocalOnlySteps()
    {
        if (scenarioContext.HasStepHashtag("local-only"))
            scenarioContext.ScenarioContainer.Resolve<StepIgnore>().Skip("local-only step");
    }

    // Runs last before each step: what the step is going to be skipped with.
    [BeforeStep(Order = 100000)]
    public void RecordSkipReason()
    {
        var skipped = scenarioContext.ScenarioContainer.Resolve<StepIgnore>().ShouldSkip(out var reason);
        var reasons = scenarioContext.TryGetValue(ReasonsKey, out List<string> list) ? list : [];
        reasons.Add(skipped ? reason : "-");
        scenarioContext[ReasonsKey] = reasons;
    }

    [Then(@"the skip reasons were ""(.*)""")]
    public void SkipReasonsWere(string expected)
    {
        var actual = string.Join(" | ", scenarioContext.Get<List<string>>(ReasonsKey));
        if (actual != expected)
            throw new InvalidOperationException($"Skip reasons were '{actual}', expected '{expected}'.");
    }

    [Then(@"the test ""(.*)"" is skipped with the reason ""(.*)""")]
    public void SkippedWithReason(string scenario, string reason)
    {
        var skips = SkipTexts(TestMethod(scenario));
        if (!skips.Contains(reason))
            throw new InvalidOperationException($"'{scenario}' is skipped with [{string.Join(", ", skips)}], expected '{reason}'.");
    }

    [Then(@"the test ""(.*)"" is not skipped")]
    public void NotSkipped(string scenario)
    {
        var skips = SkipTexts(TestMethod(scenario));
        if (skips.Length > 0)
            throw new InvalidOperationException($"'{scenario}' is skipped with [{string.Join(", ", skips)}].");
    }

    /// <summary>The generated test method of a scenario: Reqnroll names it after the title, without spaces.</summary>
    static MethodInfo TestMethod(string scenario)
    {
        var key = Key(scenario);
        return typeof(IgnoreSteps).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .SingleOrDefault(m => Key(m.Name) == key)
            ?? throw new InvalidOperationException($"No generated test method for '{scenario}'.");
    }

    /// <summary>The texts the runner skips the test with: the message of an [Ignore] or [Skip] attribute, or the Skip of
    /// xUnit's [Fact] / [Theory].</summary>
    static string[] SkipTexts(MethodInfo method) => method.GetCustomAttributesData()
        .SelectMany(a =>
            a.AttributeType.Name is "IgnoreAttribute" or "SkipAttribute"
                ? a.ConstructorArguments.Select(c => c.Value as string ?? "")
                : a.NamedArguments.Where(n => n.MemberName == "Skip").Select(n => n.TypedValue.Value as string ?? ""))
        .ToArray();

    static string Key(string s) => Regex.Replace(s, "[^A-Za-z0-9]", "").ToLowerInvariant();
}
