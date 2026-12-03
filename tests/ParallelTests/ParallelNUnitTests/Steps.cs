using System.Diagnostics;
using NUnit.Framework;
using Ohirok.Parallel;
using Reqnroll;

namespace ParallelNUnitTests;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output, ScenarioContext context, ParallelSteps parallelSteps)
{
    private readonly Stopwatch _clock = new();

    [Given("a started clock")]
    public void Start() => _clock.Start();

    [Then("result {word} arrives after {int} ms")]
    public async Task Arrives(string name, int ms)
    {
        await Task.Delay(ms);
        // The snapshot names the step that is really running.
        var running = ParallelStepContext.Current?.Text;
        if (running is not null && !running.Contains(name))
            throw new InvalidOperationException($"context of another step: {running}");
        output.WriteLine($"{name} arrived (snapshot: {running})");
    }

    [Then("attribute check {word} fails after {int} ms"), ParallelStep]
    public async Task AttributeFails(string name, int ms)
    {
        await Task.Delay(ms);
        throw new InvalidOperationException($"{name} is wrong");
    }

    [Then("check {word} fails after {int} ms")]
    public async Task Fails(string name, int ms)
    {
        await Task.Delay(ms);
        throw new InvalidOperationException($"{name} is wrong");
    }

    [Then("less than {int} ms have passed")]
    public void Passed(int ms) => Assert.That(_clock.ElapsedMilliseconds, Is.LessThan(ms));

    [BeforeParallelStep("@hooked")]
    public void Before(ParallelStepContext step, ScenarioContext scenario) => scenario["before"] = step.Text;

    [AfterParallelStep("@hooked")]
    public void After(ParallelStepContext step, ScenarioContext scenario)
        => scenario["after"] = $"{step.Text} {step.Duration.TotalMilliseconds >= 90} {step.Error is null}";

    [Then("the hooks saw alpha")]
    public void HooksSaw()
    {
        Assert.That(context["before"], Is.EqualTo("result alpha arrives after 100 ms"));
        Assert.That(context["after"], Is.EqualTo("result alpha arrives after 100 ms True True"));
    }

    [Then("a step flushes and sees the failure")]
    public async Task Flushes()
    {
        var failure = await FailureOf(parallelSteps.FlushAsync);
        Assert.That(failure.Message, Does.Contain("email is wrong"));
        await parallelSteps.FlushAsync(); // reported once: nothing left for the end of the scenario
    }

    private static async Task<AggregateException> FailureOf(Func<Task> flush)
    {
        try { await flush(); }
        catch (AggregateException ex) { return ex; }
        throw new InvalidOperationException("the flush did not fail");
    }

    [Then("the next step runs")]
    public void Next() => output.WriteLine("the next step ran");

    [Then("a step that fails at once")]
    public void FailsAtOnce() => throw new InvalidOperationException("unrelated failure");
}
