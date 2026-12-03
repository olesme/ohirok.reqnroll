using Ohirok.Parallel;
using Reqnroll;
using Shouldly;

namespace ParallelTests;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output, ScenarioContext context, ParallelSteps parallelSteps)
{
    // Every parallel step of the group has to be running at once for any of them to finish.
    private readonly TaskCompletionSource _everyoneArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _waiting;

    [StepDefinition("{word} meets {int} others")]
    public async Task Meets(string name, int others)
    {
        if (Interlocked.Increment(ref _waiting) == others + 1)
            _everyoneArrived.SetResult();
        await _everyoneArrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    // Synchronous on purpose: each blocks its thread until the others are running too.
    private readonly CountdownEvent _blocking = new(3);

    [Then("{word} blocks until all three run")]
    public void Blocks(string name)
    {
        _blocking.Signal();
        _blocking.Wait(TimeSpan.FromSeconds(10)).ShouldBeTrue($"{name} ran alone");
    }

    [BeforeStep("@skipFromCode")]
    public void SkipFromCode(ScenarioContext scenario, Ohirok.Ignore.StepIgnore ignore)
    {
        if (scenario.StepContext.StepInfo.Text == "a step that fails at once")
            ignore.Skip("not wanted here");
    }

    [StepDefinition("this step is not parallel")]
    public void NotParallel() => ParallelStepContext.Current.ShouldBeNull();

    [StepDefinition("result {word} arrives after {int} ms")]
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


    [BeforeParallelStep("@hooked")]
    public void Before(ParallelStepContext step, ScenarioContext scenario) => scenario["before"] = step.Text;

    [AfterParallelStep("@hooked")]
    public void After(ParallelStepContext step, ScenarioContext scenario)
        => scenario["after"] = $"{step.Text} {step.Duration.TotalMilliseconds >= 90} {step.Error is null}";

    [Then("the hooks saw alpha")]
    public void HooksSaw()
    {
        context["before"].ShouldBe("result alpha arrives after 100 ms");
        context["after"].ShouldBe("result alpha arrives after 100 ms True True");
    }

    [Then("a step flushes and sees the failure")]
    public async Task Flushes()
    {
        var failure = await FailureOf(parallelSteps.FlushAsync);
        failure.Message.ShouldContain("email is wrong");
        await parallelSteps.FlushAsync(); // reported once: nothing left for the end of the scenario
    }

    private static async Task<AggregateException> FailureOf(Func<Task> flush)
    {
        try { await flush(); }
        catch (AggregateException ex) { return ex; }
        throw new InvalidOperationException("the flush did not fail");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Attempts = new();

    [Then("flaky {word} succeeds on attempt {int}")]
    public async Task Flaky(string name, int attempt)
    {
        await Task.Delay(100);
        var now = Attempts.AddOrUpdate(name, 1, (_, n) => n + 1);
        output.WriteLine($"{name} attempt {now}");
        if (now < attempt)
            throw new InvalidOperationException($"{name} is not ready");
    }

    [Then("the next step runs")]
    public void Next() => output.WriteLine("the next step ran");

    [Then("a step that fails at once")]
    public void FailsAtOnce() => throw new InvalidOperationException("unrelated failure");
}
