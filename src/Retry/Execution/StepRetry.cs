using Ohirok.PluginChains.Common;
using Ohirok.Retry.Core;
using Reqnroll;

namespace Ohirok.Retry.Execution
{
    internal static class StepRetry
    {
        // The step retry of the running call; the step and its hooks read it through GetRetryContext().
        public static readonly CallLocal<RetryContext> Current = new();

        // What the generated code leaves for the next step call.
        private sealed class Mark(RetryContext context)
        {
            public RetryContext Context { get; } = context;
        }

        public static void MarkNext(ScenarioContext sc, RetryContext context) => sc.Set(new Mark(context));

        public static bool IsMarked(ScenarioContext sc) => sc.TryGetValue<Mark>(out _);

        public static RetryContext TakeMarked(ScenarioContext sc)
        {
            if (!sc.TryGetValue<Mark>(out var mark)) return null;
            sc.Remove(typeof(Mark).FullName);
            return mark.Context;
        }
    }
}