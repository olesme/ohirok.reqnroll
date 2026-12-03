using System.Diagnostics;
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

        /// <summary>Waits for the running steps, writes their results to the output and keeps the failed ones.</summary>
        public async Task CompleteAsync(ScenarioContext scenario)
        {
            if (Running.Count == 0)
                return;

            await Task.WhenAll(Running.Select(r => r.Run));
            var output = scenario.ScenarioContainer.Resolve<IReqnrollOutputHelper>();
            foreach (var (step, _) in Running)
            {
                output.WriteLine(Manager.Describe(step));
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

    /// <summary>Called by generated code.</summary>
    public static class Manager
    {
        public const string JoinStepText = "the parallel steps are completed";

        public static void MarkParallel(ITestRunner testRunner, string text, int line)
            => ParallelState.Of(testRunner.ScenarioContext).Marker = (text, line);

        /// <summary>
        /// Generated after the last step. Waits for what still runs; when a parallel step failed and the scenario is still
        /// passing, runs a real step that fails with them. A scenario that already failed keeps its error and has the
        /// results in its output only.
        /// </summary>
        public static async Task ReportAsync(ITestRunner testRunner)
        {
            var scenario = testRunner.ScenarioContext;
            if (!scenario.TryGetValue<ParallelState>(out var state))
                return;

            state.Marker = null; // a skipped step never consumed it
            await state.CompleteAsync(scenario);
            if (state.Failed.Count > 0 && scenario.ScenarioExecutionStatus == ScenarioExecutionStatus.OK)
                await testRunner.AndAsync(JoinStepText, null, null);
        }
        internal static string Describe(ParallelStepContext s)
            => $"[PARALLEL] {(s.Line > 0 ? $"line {s.Line} " : "")}'{s.Text}': " + (s.Error is null
                ? $"passed in {s.Duration.TotalMilliseconds:0} ms"
                : $"FAILED in {s.Duration.TotalMilliseconds:0} ms: {s.Error.Message}");
    }

    [Binding]
    public sealed class JoinStep(ScenarioContext scenario)
    {
        [StepDefinition(Manager.JoinStepText)]
        public void Report()
        {
            var failed = ParallelState.Of(scenario).Failed;
            throw new AggregateException(
                $"{failed.Count} parallel step(s) failed:{Environment.NewLine}"
                + string.Join(Environment.NewLine, failed.Select(Manager.Describe)),
                failed.Select(f => f.Error!));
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
                await state.CompleteAsync(scenario);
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
            contextManager.ScenarioContext.ScenarioContainer.Resolve<IReqnrollOutputHelper>()
                .WriteLine($"[PARALLEL] queued '{step.Text}' at {step.QueuedAt:HH:mm:ss.fff}");

            // A context of its own for this call: what the previous binding left (Reqnroll's holder), plus the snapshot.
            var own = OwnContext(contextManager, step);

            var run = Task.Run(async () =>
            {
                ParallelDelegateInvoker.Own.Value = own;
                var watch = Stopwatch.StartNew();
                try
                {
                    await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, new DurationHolder());
                }
                catch (Exception ex)
                {
                    step.Error = ex;
                }
                finally
                {
                    step.Duration = watch.Elapsed;
                }
            });
            state.Running.Add((step, run));
            return null!;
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
