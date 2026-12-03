using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Reqnroll;

namespace Ohirok.PluginChains.Common
{
    /// <summary>
    /// Steps that run on after the engine has moved past them. A plugin that does not await a step registers how to wait
    /// for its steps; a plugin that closes a scope of steps (a retried block) waits before it judges the scope.
    /// </summary>
    public static class DetachedSteps
    {
        private sealed class Waiters : List<Func<Task>>;

        /// <summary>Registers, once per scenario, how to wait for the steps a plugin runs detached.</summary>
        public static void Register(ScenarioContext scenarioContext, Func<Task> wait)
        {
            if (!scenarioContext.TryGetValue<Waiters>(out var waiters))
                scenarioContext.Set(waiters = new Waiters());
            waiters.Add(wait);
        }

        /// <summary>Waits until no detached step of the scenario is running.</summary>
        public static async Task WaitAsync(ScenarioContext scenarioContext)
        {
            if (!scenarioContext.TryGetValue<Waiters>(out var waiters)) return;
            foreach (var wait in waiters.ToArray())
                await wait();
        }
    }
}