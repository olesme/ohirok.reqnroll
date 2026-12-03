using Reqnroll.Bindings;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.StepHashtags.ReqnrollPlugin
{
    // Ties the step's hashtags to its call, before anything around the step is awaited.
    internal sealed class StepHashtagBindingInvoker(IAsyncBindingInvoker inner) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(IBinding binding, IContextManager contextManager, object[] arguments,
            ITestTracer testTracer, DurationHolder durationHolder)
        {
            // Set inside this async method, so it ends with the call.
            if (binding is IStepDefinitionBinding && StepExecutionContext.OfCall.Value is null
                && contextManager.ScenarioContext is { } scenario)
                StepExecutionContext.OfCall.Value = scenario.ScenarioContainer.Resolve<StepExecutionContext>().Hashtags;

            return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
        }
    }
}