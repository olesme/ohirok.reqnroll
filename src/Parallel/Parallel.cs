using Ohirok.PluginChains.Common;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll;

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

        private readonly List<Action<IReqnrollOutputHelper>> _output = [];

        internal void Hold(Action<IReqnrollOutputHelper> write)
        {
            lock (_output) _output.Add(write);
        }

        internal void WriteResult(IReqnrollOutputHelper writer)
        {
            writer.ReportDeferredStepResult(Id, Manager.Describe(this), Duration, Error);
            lock (_output)
                foreach (var write in _output)
                    write(writer);
        }
    }

    // Per scenario: the line generated before a #parallel step, and the steps that are running.
    internal sealed class ParallelState
    {
        public int? MarkedLine;
        public readonly List<(ParallelStepContext Step, Task Run)> Running = [];
        public readonly List<ParallelStepContext> Failed = [];

        // Hooks resolve from the scenario container, which is not thread-safe: one parallel step's hooks at a time.
        public readonly SemaphoreSlim Hooks = new(1, 1);

        /// <summary>
        /// Waits for the running steps. Their results are written by the SDK's deferred-output hook: the wait may happen
        /// inside the next step, whose output they are not.
        /// </summary>
        public async Task CompleteAsync(ScenarioContext scenario)
        {
            if (Running.Count == 0)
                return;

            await Task.WhenAll(Running.Select(r => r.Run));
            foreach (var (step, _) in Running)
            {
                DeferredOutput.Enqueue(scenario, step.WriteResult);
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
            DetachedSteps.Register(scenario, () => state.CompleteAsync(scenario));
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
            await state.CompleteAsync(scenario);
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

        public static void MarkParallel(ITestRunner testRunner, int line)
            => ParallelState.Of(testRunner.ScenarioContext).MarkedLine = line;

        /// <summary>Generated before the first step of a #parallelblock.</summary>
        public static Task WaitAsync(ITestRunner testRunner)
        {
            var scenario = testRunner.ScenarioContext;
            return scenario.TryGetValue<ParallelState>(out var state) ? state.CompleteAsync(scenario) : Task.CompletedTask;
        }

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

            state.MarkedLine = null; // a skipped step never consumed it
            await state.CompleteAsync(scenario);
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
    public sealed class JoinStep(ParallelSteps parallel, ScenarioContext scenario)
    {
        [StepDefinition(Manager.JoinStepText)]
        public Task Report() => parallel.FlushAsync();

        // A scenario that stopped before the generated report still waits for what it started.
        [AfterScenario(Order = 0)]
        public Task Complete() => scenario.TryGetValue<ParallelState>(out var state) ? state.CompleteAsync(scenario) : Task.CompletedTask;
    }
}