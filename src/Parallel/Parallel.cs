using System.Diagnostics;
using Ohirok.CustomBindings;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Parallel
{
    /// <summary>The step only reads, so it may run concurrently with the other parallel steps next to it.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class ParallelStepAttribute : Attribute;

    /// <summary>
    /// A snapshot of a parallel step taken when it was queued. <see cref="Current"/> is set while the step's binding
    /// really runs, when Reqnroll's own step context already belongs to another step or to none.
    /// </summary>
    public sealed class ParallelStepContext
    {
        private static readonly AsyncLocal<ParallelStepContext?> Ambient = new();

        internal ParallelStepContext(string text, int line)
        {
            Text = text;
            Line = line;
            QueuedAt = DateTimeOffset.Now;
        }

        public static ParallelStepContext? Current
        {
            get => Ambient.Value;
            internal set => Ambient.Value = value;
        }

        internal string Id { get; } = Guid.NewGuid().ToString("N");
        public string Text { get; }
        public int Line { get; }
        public DateTimeOffset QueuedAt { get; }
        public TimeSpan Duration { get; internal set; }
        public Exception? Error { get; internal set; }
    }

    // Per scenario: the marker generated before a #parallel step, and the steps that are running.
    internal sealed class ParallelState
    {
        public (string Text, int Line)? Marker;
        public readonly List<(ParallelStepContext Step, Task Run)> Running = [];
        public readonly List<ParallelStepContext> Failed = [];
        public readonly List<ParallelStepContext> Finished = [];

        // Hooks resolve from the scenario container, which is not thread-safe: one parallel step's hooks at a time.
        public readonly SemaphoreSlim Hooks = new(1, 1);

        /// <summary>Waits for the running steps and keeps their results.</summary>
        public async Task CompleteAsync()
        {
            if (Running.Count == 0)
                return;

            await Task.WhenAll(Running.Select(r => r.Run));
            foreach (var (step, _) in Running)
            {
                Finished.Add(step);
                if (step.Error is not null)
                    Failed.Add(step);
            }
            Running.Clear();
        }

        public static ParallelState Of(ScenarioContext scenario)
        {
            if (scenario.TryGetValue<ParallelState>(out var state))
                return state;
            state = new ParallelState();
            scenario.Set(state);
            return state;
        }
    }

    /// <summary>
    /// The scenario's parallel steps, for step code that needs their results before the end of the scenario. Inject it
    /// into a binding class.
    /// </summary>
    public sealed class ParallelSteps(ScenarioContext scenario)
    {
        /// <summary>
        /// Waits for the running parallel steps and throws when any failed since the last call. The step
        /// <c>the parallel steps are completed</c> does the same from a feature file.
        /// </summary>
        public async Task FlushAsync()
        {
            if (ParallelStepContext.Current is not null)
                throw new InvalidOperationException("A parallel step cannot wait for the parallel steps: it is one of them.");

            var state = ParallelState.Of(scenario);
            await state.CompleteAsync();
            if (state.Failed.Count == 0)
                return;

            var failed = state.Failed.ToList();
            state.Failed.Clear();
            throw new AggregateException(
                $"{failed.Count} parallel step(s) failed:{Environment.NewLine}"
                + string.Join(Environment.NewLine, failed.Select(Manager.Describe)),
                failed.Select(f => f.Error!));
        }
    }

    /// <summary>Called by generated code.</summary>
    public static class Manager
    {
        public const string JoinStepText = "the parallel steps are completed";

        public static void MarkParallel(ITestRunner testRunner, string text, int line)
            => ParallelState.Of(testRunner.ScenarioContext).Marker = (text, line);

        /// <summary>
        /// Generated after the last step and before a step marked #flushparallel. Waits for what runs; when a parallel step failed and the scenario is still
        /// passing, runs a real step that fails with them. A scenario that already failed keeps its error and has the
        /// results in its output only.
        /// </summary>
        public static async Task ReportAsync(ITestRunner testRunner)
        {
            var scenario = testRunner.ScenarioContext;
            if (!scenario.TryGetValue<ParallelState>(out var state))
                return;

            state.Marker = null; // a skipped step never consumed it
            await state.CompleteAsync();
            if (state.Failed.Count > 0 && scenario.ScenarioExecutionStatus == ScenarioExecutionStatus.OK)
                await RunAddedStepAsync(testRunner, JoinStepText);
        }

        // Reqnroll maps executed steps to the feature's steps with a counter in ScenarioInfo.PickleStepSequence. A step
        // added between them would take the next step's place in Cucumber messages, so the counter is taken away while it
        // runs: the engine then records it as an added step and does not advance.
        private static async Task RunAddedStepAsync(ITestRunner testRunner, string text)
        {
            var info = testRunner.ScenarioContext.ScenarioInfo;
            var sequence = PickleStepSequence.GetValue(info);
            PickleStepSequence.SetValue(info, null);
            try
            {
                await testRunner.AndAsync(text, null, null);
            }
            finally
            {
                PickleStepSequence.SetValue(info, sequence);
            }
        }

        private static readonly System.Reflection.PropertyInfo PickleStepSequence =
            typeof(ScenarioInfo).GetProperty("PickleStepSequence",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new MissingMemberException("Reqnroll no longer has ScenarioInfo.PickleStepSequence; Ohirok.Parallel needs an update.");
        internal static string Describe(ParallelStepContext s)
            => $"[PARALLEL] {(s.Line > 0 ? $"line {s.Line} " : "")}'{s.Text}': " + (s.Error is null
                ? $"passed in {s.Duration.TotalMilliseconds:0} ms"
                : $"FAILED in {s.Duration.TotalMilliseconds:0} ms: {s.Error.Message}");
    }

    [Binding]
    public sealed class JoinStep(ParallelSteps parallel, ScenarioContext scenario, IReqnrollOutputHelper output)
    {
        [StepDefinition(Manager.JoinStepText)]
        public Task Report() => parallel.FlushAsync();

        // The one place results are written: Reqnroll keeps no output written between steps, and this runs for a
        // scenario that already failed too.
        [AfterScenario(Order = 0)]
        public async Task WriteResults()
        {
            if (!scenario.TryGetValue<ParallelState>(out var state))
                return;

            await state.CompleteAsync();
            foreach (var step in state.Finished)
                output.ReportDeferredStepResult(step.Id, Manager.Describe(step), step.Duration, step.Error);
        }
    }

    // Reqnroll runs every binding in the execution context kept in the scenario's ExecutionContextHolder and writes it
    // back. Concurrent steps would share and overwrite it, so a deferred call runs in a holder of its own.
    internal sealed class ParallelDelegateInvoker(IBindingDelegateInvoker inner) : IBindingDelegateInvoker
    {
        public static readonly AsyncLocal<ExecutionContextHolder?> Own = new();

        public Task<object> InvokeDelegateAsync(Delegate bindingDelegate, object[] invokeArgs, ExecutionContextHolder executionContextHolder)
            => inner.InvokeDelegateAsync(bindingDelegate, invokeArgs, Own.Value ?? executionContextHolder);
    }

    // A chain link around the binding invoker: a marked step definition is started and not awaited.
    internal sealed class ParallelBindingInvoker(IAsyncBindingInvoker inner) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(IBinding binding, IContextManager contextManager, object[] arguments,
            ITestTracer testTracer, DurationHolder durationHolder)
        {
            // Hooks go through the same invoker as steps; only step definitions run in parallel or wait.
            if (binding is not IStepDefinitionBinding step || contextManager.ScenarioContext is not { } scenario)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            var state = ParallelState.Of(scenario);
            var marker = state.Marker;
            state.Marker = null;
            if (marker is null && !HasParallelAttribute(binding))
            {
                await state.CompleteAsync();
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }

            var info = contextManager.StepContext.StepInfo;
            return Queue(state, marker ?? (info.Text, 0), step, contextManager, arguments, testTracer);
        }

        private static bool HasParallelAttribute(IBinding binding)
            => binding is IStepDefinitionBinding { Method: Reqnroll.Bindings.Reflection.RuntimeBindingMethod method }
                && method.MethodInfo.IsDefined(typeof(ParallelStepAttribute), false);

        private object Queue(ParallelState state, (string Text, int Line) marker, IBinding binding,
            IContextManager contextManager, object[] arguments, ITestTracer testTracer)
        {
            // The container is not thread-safe: the step class is created here, on the scenario's thread.
            if (!binding.Method.Type.FullName.StartsWith("<", StringComparison.Ordinal))
                ResolveBindingInstance(binding, contextManager);

            var step = new ParallelStepContext(marker.Text, marker.Line);
            var scenario = contextManager.ScenarioContext;
            var container = scenario.ScenarioContainer;
            container.Resolve<IReqnrollOutputHelper>()
                .ReportDeferredStep(step.Id, $"[PARALLEL] queued '{step.Text}' at {step.QueuedAt:HH:mm:ss.fff}");
            var provider = container.Resolve<ICustomBindingProvider>();
            var tags = scenario.ScenarioInfo.CombinedTags;

            // A context of its own for this call: what the previous binding left (Reqnroll's holder), plus the snapshot.
            var own = OwnContext(contextManager, step);

            Task Hooks(string eventKey) => RunHooksAsync(state, provider, container, eventKey, step, tags);

            var run = Task.Run(async () =>
            {
                ParallelStepContext.Current = step;
                ParallelDelegateInvoker.Own.Value = own;
                try
                {
                    await Hooks(ParallelHookEvents.Before);
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, new DurationHolder());
                    }
                    finally
                    {
                        step.Duration = watch.Elapsed;
                    }
                }
                catch (Exception ex)
                {
                    step.Error = ex;
                }

                // After hooks see the result, as AfterStep hooks do; their own failure is kept with the step's.
                try
                {
                    await Hooks(ParallelHookEvents.After);
                }
                catch (Exception ex)
                {
                    step.Error = step.Error is null ? ex : new AggregateException(step.Error, ex);
                }
            });
            state.Running.Add((step, run));
            return null!;
        }

        private static async Task RunHooksAsync(ParallelState state, ICustomBindingProvider provider,
            Reqnroll.BoDi.IObjectContainer container, string eventKey, ParallelStepContext step, string[] tags)
        {
            await state.Hooks.WaitAsync();
            try
            {
                await CustomHookRunner.RunAsync(provider, eventKey, container, step, () =>
                {
                    var states = new List<string>();
                    CustomHookStates.AddTags(states, tags, '@');
                    CustomHookStates.AddException(states, step.Error);
                    return [.. states];
                });
            }
            finally
            {
                state.Hooks.Release();
            }
        }

        private static ExecutionContextHolder OwnContext(IContextManager contextManager, ParallelStepContext step)
        {
            var shared = contextManager.ScenarioContext.ScenarioContainer.Resolve<ExecutionContextHolder>().Value;
            var own = new ExecutionContextHolder();
            ExecutionContext.Run((shared ?? ExecutionContext.Capture()!).CreateCopy(), _ =>
            {
                ParallelStepContext.Current = step;
                own.Value = ExecutionContext.Capture();
            }, null);
            return own;
        }

        private static void ResolveBindingInstance(IBinding binding, IContextManager contextManager)
        {
            if (binding.Method is Reqnroll.Bindings.Reflection.RuntimeBindingMethod method && !method.MethodInfo.IsStatic)
                contextManager.ScenarioContext.ScenarioContainer.Resolve(method.MethodInfo.ReflectedType);
        }
    }
}
