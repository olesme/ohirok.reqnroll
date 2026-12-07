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
        IContextManager contextManager) : IReqnrollOutputHelper
    {
        public void WriteLine(string message)
        {
            var scenario = contextManager.ScenarioContext;
            var held = scenario != null && !OpenBindings.Of(events).Any;
            var plain = ReportMarkers.ToPlainText(message);
            if (!held && plain == message)
            {
                inner.WriteLine(message);
                return;
            }

            var added = new OutputAddedEvent(message, contextManager.FeatureContext?.FeatureInfo, scenario?.ScenarioInfo);
            traceListener.WriteTestOutput(plain);
            if (held)
                DeferredOutput.Enqueue(scenario!, _ => events.PublishEventAsync(added));
            else
                events.PublishEventAsync(added);
        }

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

    /// <summary>How many steps and hooks of a test thread are open, from Reqnroll's execution events.</summary>
    internal sealed class OpenBindings
    {
        private static readonly ConditionalWeakTable<ITestThreadExecutionEventPublisher, OpenBindings> Threads = new();
        private int _count;

        public bool Any => _count > 0;

        public static OpenBindings Of(ITestThreadExecutionEventPublisher events) => Threads.GetValue(events, Subscribe);

        private static OpenBindings Subscribe(ITestThreadExecutionEventPublisher events)
        {
            var open = new OpenBindings();
            events.AddHandler<StepStartedEvent>(_ => open._count++);
            events.AddHandler<StepFinishedEvent>(_ => open._count--);
            events.AddHandler<HookBindingStartedEvent>(_ => open._count++);
            events.AddHandler<HookBindingFinishedEvent>(_ => open._count--);
            return open;
        }
    }
}
