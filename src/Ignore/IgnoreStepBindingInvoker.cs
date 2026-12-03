using Ohirok.PluginChains.Common.Reporting;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Events;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Ignore
{
    /// <summary>Runs a step definition unless <see cref="StepIgnore"/> says the step is skipped; a skipped step is traced,
    /// written to the output with its reason and reported as a <c>StepSkipped</c> issue.</summary>
    internal sealed class IgnoreStepBindingInvoker(IAsyncBindingInvoker inner) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            if (binding is not IStepDefinitionBinding)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            var sc = contextManager.ScenarioContext;
            var ignore = sc.ScenarioContainer.Resolve<StepIgnore>();
            // A step that runs leaves the ignore state alone: it may be awaited later (parallel steps), when the state
            // is already the next step's.
            if (!ignore.ShouldSkip(out var reason))
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            try
            {
                testTracer.TraceStepSkipped(new Exception(reason));
                var publisher = sc.ScenarioContainer.Resolve<ITestThreadExecutionEventPublisher>();
                await publisher.PublishEventAsync(new StepSkippedEvent());
                foreach (var handler in sc.ScenarioContainer.ResolveAll<ISkippedStepHandler>())
                    handler.Handle(sc);
                await publisher.PublishEventAsync(new OutputAddedEvent(
                    $"-> skipped: {reason}",
                    contextManager.FeatureContext.FeatureInfo,
                    sc.ScenarioInfo));
                if (IgnoreConfig.Section.MarkSkippedInReport)
                    contextManager.StepContext.Status = ScenarioExecutionStatus.Skipped;

                sc.ScenarioContainer.Resolve<IReqnrollOutputHelper>().ReportIssue(
                    ReportIssueCategory.StepSkipped, "Ohirok.Ignore", reason,
                    tags: sc.ScenarioInfo.Tags, hashtags: ignore.Hashtags);

                return null;
            }
            finally
            {
                ignore.StepDone();
            }
        }
    }
}
