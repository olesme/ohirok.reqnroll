using NUnit.Framework;
using Reqnroll;

namespace ParallelNUnitSmoke.StepDefinitions;

[Binding]
public sealed class ParallelSmokeSteps
{
    private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrived;
    private int _finished;

    [Then("{word} meets the other")]
    public async Task Meets(string name)
    {
        if (Interlocked.Increment(ref _arrived) == 2)
            _both.SetResult();
        await _both.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Interlocked.Increment(ref _finished);
    }

    [Then("both have finished")]
    public void BothFinished() => Assert.That(_finished, Is.EqualTo(2));
}