using System.Runtime.CompilerServices;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll.Bindings;
using Reqnroll.Events;

namespace RetryTests.StepDefinitions
{
    /// <summary>Records output events as Reqnroll's message formatter sees them: with or without an open step or hook.</summary>
    public sealed class OutputProbe
    {
        // Internal in Reqnroll; the message formatter names the executed step by it.
        private static readonly System.Reflection.PropertyInfo PickleStepId = typeof(StepInfo).GetProperty("PickleStepId",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!;

        private int _open;

        public List<(string Message, bool WhileOpen)> Received { get; } = [];

        public List<(string Text, string? PickleStepId)> Steps { get; } = [];

        public static OutputProbe Attach(ITestThreadExecutionEventPublisher events)
        {
            // Attached from inside a hook, which is therefore already open.
            var probe = new OutputProbe { _open = 1 };
            events.AddHandler<StepStartedEvent>(e =>
            {
                probe._open++;
                probe.Steps.Add((e.StepContext.StepInfo.Text, (string?)PickleStepId.GetValue(e.StepContext.StepInfo)));
            });
            events.AddHandler<StepFinishedEvent>(_ => probe._open--);
            events.AddHandler<HookBindingStartedEvent>(_ => probe._open++);
            events.AddHandler<HookBindingFinishedEvent>(_ => probe._open--);
            events.AddHandler<OutputAddedEvent>(e => probe.Received.Add((e.Text, probe._open > 0)));
            return probe;
        }

        public void ShouldHaveReceivedWhileOpen(string message)
            => Received.Where(r => r.Message == message).Select(r => r.WhileOpen).ShouldBe([true]);
    }

    public sealed record Converted(string Value);

    [Binding]
    public sealed class OutputProbeSteps(ScenarioContext scenario, IReqnrollOutputHelper output)
    {
        private static readonly ConditionalWeakTable<ITestThreadExecutionEventPublisher, OutputProbe> Probes = new();
        private string? _expectedAtEnd;
        private (int Attempts, int Steps)? _expectedBlock;

        // Order int.MinValue + 1: attached before the scenario writes anything, once per test thread.
        [BeforeScenario("outputprobe", Order = int.MinValue + 1)]
        public void Attach(ITestThreadExecutionEventPublisher events)
        {
            var probe = Probes.GetValue(events, OutputProbe.Attach);
            probe.Received.Clear();
            probe.Steps.Clear();
            scenario.Set(probe);
        }

        [StepArgumentTransformation]
        public Converted Convert(string value)
        {
            if (scenario.ScenarioInfo.CombinedTags.Contains("outputprobe"))
                output.WriteLine($"converted {value}");
            return new Converted(value);
        }

        [Given("a value written about while it is converted: {}")]
        public void GivenAValue(Converted value) { }

        // Checked after the scenario's steps: the write waits for the first hook that follows them.
        [Then("reporters receive {string} once, from an open hook, as written after {int} steps")]
        public void ThenReceived(string message, int steps) => _expectedAtEnd = ReportMarkers.WrapAt(steps, message);

        [Then("every execution of a step was recorded as that step of the feature")]
        public void ThenEveryExecutionKeptItsPlace()
        {
            var steps = scenario.Get<OutputProbe>().Steps;
            steps.Count.ShouldBeGreaterThan(steps.Select(s => s.Text).Distinct().Count(), "the block has to be retried");
            var places = steps.Distinct().ToList();
            places.Select(p => p.Text).ShouldBeUnique();
            places.Select(p => p.PickleStepId).ShouldBeUnique();
        }

        [Then("reporters receive {int} failed attempts of a block of {int} steps")]
        public void ThenFailedAttempts(int attempts, int steps) => _expectedBlock = (attempts, steps);

        // The restarts are written between steps, so they too arrive after the scenario's steps.
        [AfterScenario("outputprobe", Order = 1)]
        public void CheckAttemptsAtEnd()
        {
            if (_expectedBlock is not { } block) return;
            var received = scenario.Get<OutputProbe>().Received.Select(r => r.Message).ToList();
            received.Count(m => m.Contains("kind=\"failed\" scope=\"block\"") && m.Contains("Intentional failure")
                && m.Contains("details=\"")).ShouldBe(block.Attempts);
            received.Count(m => m.Contains("kind=\"skipped\"")).ShouldBe(block.Attempts * (block.Steps - 1));
            received.Count(m => m.Contains("kind=\"restart\"") && m.Contains($"steps=\"{block.Steps}\""))
                .ShouldBe(block.Attempts);
        }

        [AfterScenario("outputprobe")]
        public void CheckAtEnd()
        {
            if (_expectedAtEnd != null)
                scenario.Get<OutputProbe>().ShouldHaveReceivedWhileOpen(_expectedAtEnd);
        }
    }
}
