using System.Collections.Concurrent;
using Reqnroll;

namespace Ohirok.Repeat
{
    /// <summary>Called by the code the Repeat generator plugin adds to a scenario tagged <c>@repeat:N:sequential</c> or <c>@repeat:N:parallel:K</c>.</summary>
    public static class Manager
    {
        static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

        /// <summary>
        /// Runs the generated test method body once a place in the gate of this scenario is free. The place is held until
        /// the scenario's container is disposed, which Reqnroll does after the <c>AfterScenario</c> hooks, so the next run
        /// starts only when the previous one has cleaned up. A test waiting for its place occupies a worker of the test
        /// runner meanwhile.
        /// </summary>
        public static async Task GateAsync(ITestRunner testRunner, string key, int limit, Func<Task> scenarioBody)
        {
            var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(limit, limit));
            await gate.WaitAsync().ConfigureAwait(false);
            var place = new Place(gate);
            var before = testRunner.ScenarioContext;
            try
            {
                await scenarioBody().ConfigureAwait(false);
            }
            finally
            {
                var context = testRunner.ScenarioContext;
                // No scenario context of its own was created (the body failed before it started), so there are no hooks to wait for.
                if (context == null || ReferenceEquals(context, before))
                    place.Dispose();
                else
                    context.ScenarioContainer.RegisterInstanceAs(place, dispose: true);
            }
        }

        sealed class Place(SemaphoreSlim gate) : IDisposable
        {
            int _released;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _released, 1) == 0) gate.Release();
            }
        }
    }
}
