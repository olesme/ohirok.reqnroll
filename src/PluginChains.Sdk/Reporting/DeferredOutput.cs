using System;
using System.Collections.Generic;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Bindings.Reflection;
using Reqnroll.BoDi;

namespace Ohirok.PluginChains.Common.Reporting
{
    /// <summary>
    /// Writes put off to the end of the scenario. The queued writes run in an <c>AfterScenario</c> hook that the SDK
    /// registers once, with order <see cref="int.MinValue"/>: right after the last step, before your own hooks.
    /// <para>Ordinary output needs none of this: <see cref="IReqnrollOutputHelper"/> may be called anywhere. Use the queue
    /// for text that would otherwise land under an unrelated step.</para>
    /// </summary>
    public static class DeferredOutput
    {
        // ScenarioContext keys values by type name, so a type of our own keeps the slot from colliding with anyone's.
        private sealed class Queue
        {
            public readonly List<Action<IReqnrollOutputHelper>> Writes = [];
            public bool Done;
        }

        /// <summary>
        /// Queues <paramref name="write"/> to run in this scenario's <c>AfterScenario</c> hook of the SDK. Once that hook
        /// has run, the write runs at once.
        /// </summary>
        public static void Enqueue(ScenarioContext scenarioContext, Action<IReqnrollOutputHelper> write)
        {
            if (scenarioContext == null) throw new ArgumentNullException(nameof(scenarioContext));
            if (write == null) throw new ArgumentNullException(nameof(write));
            var queue = QueueOf(scenarioContext);
            lock (queue)
            {
                if (!queue.Done)
                {
                    queue.Writes.Add(write);
                    return;
                }
            }
            write(scenarioContext.ScenarioContainer.Resolve<IReqnrollOutputHelper>());
        }

        /// <summary>Runs and clears the queued writes now. Call it only while a step or hook is current.</summary>
        public static void Flush(ScenarioContext scenarioContext) => Run(scenarioContext, done: false);

        internal static void Complete(ScenarioContext scenarioContext) => Run(scenarioContext, done: true);

        private static Queue QueueOf(ScenarioContext scenarioContext)
        {
            lock (scenarioContext)
            {
                if (!scenarioContext.TryGetValue<Queue>(out var queue))
                {
                    queue = new Queue();
                    scenarioContext.Set(queue);
                }
                return queue;
            }
        }

        private static void Run(ScenarioContext scenarioContext, bool done)
        {
            var queue = QueueOf(scenarioContext);
            Action<IReqnrollOutputHelper>[] writes;
            lock (queue)
            {
                writes = [.. queue.Writes];
                queue.Writes.Clear();
                queue.Done |= done;
            }
            if (writes.Length == 0) return;
            var output = scenarioContext.ScenarioContainer.Resolve<IReqnrollOutputHelper>();
            foreach (var write in writes) write(output);
        }
        /// <summary>True for the SDK's own flush hook, so a binding-invoker chain link (retry, timeouts, expected
        /// failures) can let it through untouched.</summary>
        public static bool IsFlushHook(IBinding binding)
            => binding.Method is RuntimeBindingMethod method && method.MethodInfo.DeclaringType == typeof(DeferredOutputHook);

        private sealed class Registered;

        internal static void RegisterFlushHook(IObjectContainer globalContainer)
        {
            if (globalContainer.IsRegistered<Registered>()) return;
            globalContainer.RegisterInstanceAs(new Registered());

            var registry = globalContainer.Resolve<IBindingRegistry>();
            var factory = globalContainer.Resolve<IBindingFactory>();
            registry.RegisterHookBinding(factory.CreateHookBinding(
                new RuntimeBindingMethod(typeof(DeferredOutputHook).GetMethod(nameof(DeferredOutputHook.FlushDeferredOutput))),
                HookType.AfterScenario, null, int.MinValue));
        }
    }

    /// <summary>The flush hook <see cref="DeferredOutput"/> registers by hand (no [Binding] scanning needed).</summary>
    internal sealed class DeferredOutputHook(ScenarioContext scenarioContext)
    {
        public void FlushDeferredOutput() => DeferredOutput.Complete(scenarioContext);
    }
}
