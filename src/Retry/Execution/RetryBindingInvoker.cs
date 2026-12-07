using System.Reflection;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Retry.Attributes;
using Ohirok.Retry.Config;
using Ohirok.Retry.Core;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Bindings.Reflection;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Retry.Execution
{
    internal sealed class RetryBindingInvoker(IAsyncBindingInvoker inner) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            // The SDK's deferred-output flush hook must never be retry/timeout-tracked itself - it runs
            // once, after the retry loop (and its RetryContext) has already been finalized/disposed.
            if (DeferredOutput.IsFlushHook(binding))
            {
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }

            var sc = contextManager.ScenarioContext;

            if (sc == null)
            {
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }

            if (binding is IStepDefinitionBinding && sc.TryGetValue<RetryContext>(out var block) && block.Type == RetryType.Block)
                block.StepsInAttempt++;

            // A step retry belongs to one call: its mark is taken before anything is awaited, so calls that run at once
            // keep their own. The context in ScenarioContext is that of a retried block or scenario.
            if (binding is IStepDefinitionBinding && StepRetry.TakeMarked(sc) is { } marked)
                return await ExecuteStepRetry(marked, binding, contextManager, arguments, testTracer, durationHolder, sc);

            if (!sc.TryGetValue<RetryContext>(out var ctx))
            {
                if (binding is IStepDefinitionBinding && StepRetry.Current.Value is null && RetryConfig.AllowRetryStepAttribute && binding.Method is RuntimeBindingMethod rbm)
                {
                    var attr = rbm.MethodInfo.GetCustomAttribute<RetryStepAttribute>();
                    if (attr != null)
                    {
                        return await ExecuteWithStepRetry(attr, binding, contextManager, arguments, testTracer, durationHolder, sc);
                    }
                }

                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }

            return ctx.Type switch
            {
                RetryType.Block when binding is IStepDefinitionBinding =>
                    await ExecuteBlockStep(ctx, binding, contextManager, arguments, testTracer, durationHolder, sc),

                RetryType.Test =>
                    await ExecuteWithErrorTracking(ctx, binding, contextManager, arguments, testTracer, durationHolder),

                _ => await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder)
            };
        }

        private async Task<object> ExecuteWithStepRetry(
            RetryStepAttribute attr,
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder,
            ScenarioContext sc)
            => await ExecuteStepRetry(attr.CreateContext(contextManager), binding, contextManager, arguments,
                testTracer, durationHolder, sc);
        private async Task<object> ExecuteBlockStep(
            RetryContext ctx,
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder,
            ScenarioContext sc)
        {
            await RetryExecutor.ExecuteBlockStepAsync(
                ctx,
                () => inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder),
                sc);
            return null;
        }

        private async Task<object> ExecuteStepRetry(
            RetryContext ctx,
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder,
            ScenarioContext sc)
        {
            // Set inside this async method, so it ends with the call.
            StepRetry.Current.Value = ctx;
            try
            {
                return await RetryExecutor.ExecuteStepAsync(
                    ctx,
                    () => inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder),
                    sc);
            }
            finally
            {
                ctx.Dispose();
            }
        }
        private async Task<object> ExecuteWithErrorTracking(
            RetryContext ctx,
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            RetryExecutor.ThrowIfTimedOut(ctx);

            try
            {
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }
            catch (Exception ex) when (ctx.EndingRetriedAttempt && binding is IHookBinding { HookType: HookType.AfterScenario })
            {
                // An AfterScenario hook of an attempt that is about to be retried. Rethrowing would make Reqnroll skip
                // the remaining AfterScenario hooks of this attempt; it remembers the hook steps a test case had on its
                // first run, so a hook skipped here and run on the final attempt breaks the final attempt's teardown.
                // The attempt has failed already; the hook's failure is shown on it as a warning instead.
                var real = (ex as TargetInvocationException)?.InnerException ?? ex;
                contextManager.ScenarioContext?.ScenarioContainer.Resolve<IReqnrollOutputHelper>().EmbedWarning(
                    System.Net.WebUtility.HtmlEncode($"AfterScenario hook of attempt {ctx.Attempt} failed: {real.GetType().Name}: {real.Message}"));
                return null;
            }
            catch (Exception ex)
            {
                ctx.RecordError(ex);
                throw;
            }
        }
    }
}
