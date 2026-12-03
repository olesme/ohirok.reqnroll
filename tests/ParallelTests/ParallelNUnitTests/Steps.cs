using System.Diagnostics;
using NUnit.Framework;
using Ohirok.Parallel;
using Reqnroll;

namespace ParallelNUnitTests;

[Binding]
public sealed class Steps(IReqnrollOutputHelper output)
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

    [Then("the next step runs")]
    public void Next() => output.WriteLine("the next step ran");

    [Then("a step that fails at once")]
    public void FailsAtOnce() => throw new InvalidOperationException("unrelated failure");
}
