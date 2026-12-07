using System.Runtime.CompilerServices;
using Reqnroll;
using Reqnroll.Events;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.PluginChains.Common.Reporting
{
    /// <summary>
    /// Reqnroll's reporters keep output only while a step or a hook is open. This link writes the readable text to the
    /// test runner at once, wherever the call comes from, and holds the reporters' event back until the scenario's
    /// <see cref="DeferredOutput"/> hook when nothing is open.
    /// </summary>
    internal sealed class OutputChainLink(
        IReqnrollOutputHelper inner,
        ITestThreadExecutionEventPublisher events,
        ITraceListener traceListener,
        IContextManager contextManager,
        IColorOutputHelper colors,
        IColorOutputTheme theme) : IReqnrollOutputHelper
    {
        public void WriteLine(string message)
        {
            var scenario = contextManager.ScenarioContext;
            var held = scenario != null && !OpenBindings.Of(events).Any;
            var plain = ReportMarkers.ToPlainText(message, Label);
            if (!held && plain == message)
            {
                inner.WriteLine(message);
                return;
            }

            var added = new OutputAddedEvent(held ? ReportMarkers.WrapAt(OpenBindings.StepsStarted(scenario!), message) : message,
                contextManager.FeatureContext?.FeatureInfo, scenario?.ScenarioInfo);
            traceListener.WriteTestOutput(plain);
            if (held)
                DeferredOutput.Enqueue(scenario!, _ => events.PublishEventAsync(added));
            else
                events.PublishEventAsync(added);
        }

        // Coloured as Reqnroll colours its own trace: with "coloredOutput" on and NO_COLOR unset.
        private string Label(string name) => colors.Colorize($"[{name}]", name switch
        {
            "error" or nameof(ReportIssueCategory.HookFailed) or nameof(ReportIssueCategory.RetryTimedOut)
                or nameof(ReportIssueCategory.XFailPassed) => theme.Error,
            "info" or "image" or "html" => theme.Keyword,
            _ => theme.Warning
        });

        public void WriteLine(string format, params object[] args) => WriteLine(string.Format(format, args));

        public void AddAttachment(string filePath)
        {
            var scenario = contextManager.ScenarioContext;
            if (scenario != null && !OpenBindings.Of(events).Any)
                DeferredOutput.Enqueue(scenario, _ => inner.AddAttachment(filePath));
            else
                inner.AddAttachment(filePath);
        }
    }

    /// <summary>How many steps and hooks of a test thread are open, and how many steps a scenario has started, from
    /// Reqnroll's execution events.</summary>
    internal sealed class OpenBindings
    {
        private static readonly ConditionalWeakTable<ITestThreadExecutionEventPublisher, OpenBindings> Threads = new();
        private int _count;

        public bool Any => _count > 0;

        public static OpenBindings Of(ITestThreadExecutionEventPublisher events) => Threads.GetValue(events, Subscribe);

        // Keyed by the context itself: a retried scenario gets a new one and counts from the start again.
        private static readonly ConditionalWeakTable<object, StepCount> Steps = new();

        public static int StepsStarted(object scenarioContext)
            => Steps.TryGetValue(scenarioContext, out var steps) ? steps.Value : 0;

        private sealed class StepCount
        {
            public int Value;
        }
        private static OpenBindings Subscribe(ITestThreadExecutionEventPublisher events)
        {
            var open = new OpenBindings();
            events.AddHandler<StepStartedEvent>(started =>
            {
                open._count++;
                Steps.GetOrCreateValue(started.ScenarioContext).Value++;
            });
            events.AddHandler<StepFinishedEvent>(_ => open._count--);
            events.AddHandler<HookBindingStartedEvent>(_ => open._count++);
            events.AddHandler<HookBindingFinishedEvent>(_ => open._count--);
            return open;
        }
    }
}
