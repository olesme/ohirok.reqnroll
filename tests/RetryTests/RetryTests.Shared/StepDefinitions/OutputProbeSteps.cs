using System.Runtime.CompilerServices;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll.Events;

namespace RetryTests.StepDefinitions
{
    /// <summary>Records output events as Reqnroll's message formatter sees them: with or without an open step or hook.</summary>
    public sealed class OutputProbe
    {
        private int _open;

        public List<(string Message, bool WhileOpen)> Received { get; } = [];

        public static OutputProbe Attach(ITestThreadExecutionEventPublisher events)
        {
            // Attached from inside a hook, which is therefore already open.
            var probe = new OutputProbe { _open = 1 };
            events.AddHandler<StepStartedEvent>(_ => probe._open++);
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

        // Order int.MinValue + 1: attached before the scenario writes anything, once per test thread.
        [BeforeScenario("outputprobe", Order = int.MinValue + 1)]
        public void Attach(ITestThreadExecutionEventPublisher events)
        {
            var probe = Probes.GetValue(events, OutputProbe.Attach);
            probe.Received.Clear();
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

        [AfterScenario("outputprobe")]
        public void CheckAtEnd()
        {
            if (_expectedAtEnd != null)
                scenario.Get<OutputProbe>().ShouldHaveReceivedWhileOpen(_expectedAtEnd);
        }
    }
}
