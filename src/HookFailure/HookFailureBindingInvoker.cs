using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.Bindings.Reflection;
using Reqnroll.BoDi;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.HookFailure
{
    /// <summary>
    /// A binding-invoker chain link around the cleanup hooks (<c>[AfterScenario]</c>, <c>[AfterFeature]</c>,
    /// <c>[AfterTestRun]</c>).
    /// </summary>
    /// <remarks>
    /// Reqnroll runs the hooks of one kind in a loop that ends at the first exception that reaches it. This link keeps a
    /// failing hook's exception from reaching the loop, so Reqnroll calls the next hook; it decides for each hook whether
    /// to run it at all; and when the last hook of Reqnroll's list has run it throws the failures that fail the test, so
    /// Reqnroll then fails it as usual. While the failing hook still runs, the link writes its error and an issue to the
    /// output, which keeps them with that hook. Reqnroll publishes every hook's start and end itself, called or not, so
    /// the test case keeps the same hook steps.
    /// </remarks>
    internal sealed class HookFailureBindingInvoker(IAsyncBindingInvoker inner, IBindingRegistry bindingRegistry) : IAsyncBindingInvoker
    {
        internal const string SourcePlugin = "Ohirok.HookFailure";

        private static readonly ConditionalWeakTable<object, HookRun> Runs = new();
        private static readonly object TestRunKey = new();

        public async Task<object> InvokeBindingAsync(
            IBinding binding,
            IContextManager contextManager,
            object[] arguments,
            ITestTracer testTracer,
            DurationHolder durationHolder)
        {
            if (binding is not IHookBinding hook || HookFailureConfig.PolicyFor(hook.HookType) is not { } policy)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            var key = RunKey(hook.HookType, contextManager);
            var run = Runs.GetValue(key, _ => new HookRun());
            var name = $"{hook.Method.Type.Name}.{hook.Method.Name}";
            var method = (hook.Method as RuntimeBindingMethod)?.MethodInfo;

            object result = null!;
            // The SDK's output flush always runs: it is the last [AfterScenario] hook (order int.MaxValue) and writes what
            // other plugins deferred to the end of the scenario.
            if (DeferredOutput.IsFlushHook(binding) || run.ShouldRun(method))
            {
                try
                {
                    result = await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
                }
                catch (Exception thrown)
                {
                    var error = thrown is TargetInvocationException { InnerException: { } innerError } ? innerError : thrown;
                    var decision = new HookFailureContext(hook.HookType, name, error, contextManager.ScenarioContext,
                        contextManager.FeatureContext, HookFailureConfig.Stops(policy), HookFailureConfig.Reports(policy));
                    await HookFailureHooks.RunAsync(decision, ContainerOf(hook.HookType, contextManager));
                    run.Record(name, error, decision);
                    WriteFailure(contextManager, decision);
                }
            }
            else
            {
                Write(contextManager, $"-> skipped: an earlier [{hook.HookType}] hook failed");
            }

            if (IsLast(hook, contextManager))
            {
                Runs.Remove(key);
                run.ThrowFailures(hook.HookType, name);
            }

            return result;
        }

        /// <summary>Whether the hook is the last one Reqnroll runs: Reqnroll's own list for the hook type, the hooks whose
        /// scope matches, one per method, ordered by <see cref="IHookBinding.HookOrder"/>.</summary>
        private bool IsLast(IHookBinding hook, IContextManager contextManager)
        {
            var stepContext = new StepContext(contextManager.FeatureContext?.FeatureInfo, contextManager.ScenarioContext?.ScenarioInfo);
            var last = bindingRegistry.GetHooks(hook.HookType)
                .Where(h => !h.IsScoped || h.BindingScope.Match(stepContext, out _))
                .GroupBy(h => h.Method)
                .Select(group => group.First())
                .OrderBy(h => h.HookOrder)
                .LastOrDefault();
            return ReferenceEquals(last, hook);
        }

        /// <summary>One run of a hook type's hooks: per scenario, per feature, or the test run.</summary>
        private static object RunKey(HookType hookType, IContextManager contextManager) => hookType switch
        {
            HookType.AfterScenario => contextManager.ScenarioContext,
            HookType.AfterFeature => contextManager.FeatureContext,
            _ => TestRunKey
        };

        private static IObjectContainer ContainerOf(HookType hookType, IContextManager contextManager) => hookType switch
        {
            HookType.AfterScenario => contextManager.ScenarioContext.ScenarioContainer,
            HookType.AfterFeature => contextManager.FeatureContext.FeatureContainer,
            _ => contextManager.TestThreadContext.TestThreadContainer
        };

        /// <summary>The failure in the scenario's output and as an issue, for <c>[AfterScenario]</c> hooks: only a scenario
        /// has an output to show them in.</summary>
        private static void WriteFailure(IContextManager contextManager, HookFailureContext failure)
        {
            var scenario = contextManager.ScenarioContext;
            if (failure.HookType != HookType.AfterScenario || scenario == null) return;
            var output = scenario.ScenarioContainer.Resolve<IReqnrollOutputHelper>();
            var text = $"[{failure.HookType}] {failure.Hook} failed: {failure.Exception.GetType().Name}: {failure.Exception.Message}";
            output.WriteLine("-> error: " + text);
            output.ReportIssue(ReportIssueCategory.HookFailed, SourcePlugin,
                failure.Reports ? text + " (reported; the test does not fail for it)" : text,
                tags: scenario.ScenarioInfo.Tags);
        }

        private static void Write(IContextManager contextManager, string text)
        {
            var scenario = contextManager.ScenarioContext;
            if (scenario == null) return;
            scenario.ScenarioContainer.Resolve<IReqnrollOutputHelper>().WriteLine(text);
        }

        private sealed class HookRun
        {
            private readonly List<(string Hook, Exception Error, bool Reported)> _failures = [];
            private bool _stopped;

            public bool ShouldRun(MethodInfo? method)
            {
                if (_failures.Count == 0) return true;
                if (method?.IsDefined(typeof(RunDespiteFailuresAttribute), inherit: true) == true) return true;
                if (method?.IsDefined(typeof(SkipAfterFailureAttribute), inherit: true) == true) return false;
                return !_stopped;
            }

            public void Record(string hook, Exception error, HookFailureContext decision)
            {
                _failures.Add((hook, error, decision.Reports));
                _stopped |= decision.StopsRemaining;
            }

            /// <summary>The failures that fail the test, thrown from the last hook of the list: an
            /// <see cref="AggregateException"/> naming each failed hook, since that last hook is usually another one (the
            /// SDK's output flush, which runs last); a failure of the last hook itself alone is thrown as it was.</summary>
            public void ThrowFailures(HookType hookType, string currentHook)
            {
                var failing = _failures.Where(f => !f.Reported).ToList();
                if (failing.Count == 0) return;
                if (failing.Count == 1 && failing[0].Hook == currentHook)
                    ExceptionDispatchInfo.Capture(failing[0].Error).Throw();

                throw new AggregateException(
                    $"{failing.Count} [{hookType}] hook{(failing.Count == 1 ? "" : "s")} failed: "
                    + string.Join("; ", failing.Select(f => $"{f.Hook}: {f.Error.GetType().Name}: {f.Error.Message}")),
                    failing.Select(f => f.Error));
            }
        }
    }
}
