using System.Diagnostics;
using Reqnroll.Bindings;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Telemetry
{
    /// <summary>Makes the span of the step or hook current while its method runs, so spans started in it (HttpClient
    /// calls, your own activities) nest under it and outgoing requests carry its trace context. The span itself is
    /// started and ended from Reqnroll's events by <see cref="ReqnrollTracing"/>.</summary>
    internal sealed class TracingBindingInvoker(IAsyncBindingInvoker inner, ReqnrollTracing tracing) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            var span = tracing.SpanOf(binding, contextManager);
            if (span == null)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            // An async method's changes to Activity.Current stay inside it: set here, it flows into the binding only.
            Activity.Current = span;
            return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
        }
    }
}
