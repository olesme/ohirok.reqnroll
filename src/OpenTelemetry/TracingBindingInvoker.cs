using System.Diagnostics;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Telemetry
{
    /// <summary>
    /// Makes the span of the step or hook current while its method runs, so spans started in it (HttpClient calls, your
    /// own activities) nest under it and outgoing requests carry its trace context. The span itself is started and ended
    /// from Reqnroll's events by <see cref="ReqnrollTracing"/>.
    /// </summary>
    /// <remarks>
    /// Within a scenario Reqnroll runs each binding method in the execution context captured at the end of the previous
    /// binding (its <see cref="ExecutionContextHolder"/>, kept in the scenario container), so that AsyncLocal values set in
    /// a hook reach the steps. <see cref="Activity.Current"/> is such a value: it is set inside that stored context before
    /// the method runs and put back after it, leaving every other value of the context as the bindings left it.
    /// Feature and test-run hooks run outside a scenario, in the caller's context, where setting it here is enough.
    /// </remarks>
    internal sealed class TracingBindingInvoker(IAsyncBindingInvoker inner, ReqnrollTracing tracing) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            if (binding is IStepDefinitionBinding)
                tracing.LinkTraceOnce(contextManager);

            var span = tracing.SpanOf(binding, contextManager);
            if (span == null)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            // Changes to Activity.Current in this async method stay inside it.
            Activity.Current = span;
            var holder = contextManager.ScenarioContext?.ScenarioContainer.Resolve<ExecutionContextHolder>();
            if (holder == null)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            Activity? previous = null;
            holder.Value ??= CaptureWithout(span);
            RunIn(holder, () =>
            {
                previous = Activity.Current;
                Activity.Current = span;
            });
            try
            {
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }
            finally
            {
                RunIn(holder, () => Activity.Current = previous);
            }
        }

        /// <summary>The caller's context as it was before this link made the span current.</summary>
        private static ExecutionContext? CaptureWithout(Activity span)
        {
            Activity.Current = span.Parent;
            try
            {
                return ExecutionContext.Capture();
            }
            finally
            {
                Activity.Current = span;
            }
        }

        /// <summary>Runs the change inside the holder's context and keeps the resulting context for the next binding.</summary>
        private static void RunIn(ExecutionContextHolder holder, Action change)
        {
            var context = holder.Value;
            if (context == null) return;
            ExecutionContext.Run(context.CreateCopy(), _ =>
            {
                change();
                holder.Value = ExecutionContext.Capture();
            }, null);
        }
    }
}
