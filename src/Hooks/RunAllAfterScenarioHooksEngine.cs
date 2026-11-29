using System.Runtime.ExceptionServices;
using Reqnroll;
using Reqnroll.Analytics;
using Reqnroll.Bindings;
using Reqnroll.Configuration;
using Reqnroll.EnvironmentAccess;
using Reqnroll.ErrorHandling;
using Reqnroll.Events;
using Reqnroll.Infrastructure;
using Reqnroll.Plugins;
using Reqnroll.Tracing;
using Reqnroll.UnitTestProvider;

namespace Ohirok.Hooks
{
    /// <summary>
    /// Reqnroll's execution engine, except that a failing [AfterScenario] hook does not stop the ones after it.
    /// </summary>
    /// <remarks>
    /// Reqnroll runs a hook type's hooks in one loop and leaves it at the first exception. Here each [AfterScenario]
    /// hook still runs through Reqnroll's own <see cref="TestExecutionEngine.InvokeHookAsync"/>, which reports it
    /// (started, finished, its own error) to the output, the formatters and the reports; its error is collected instead
    /// of ending the loop. When the last hook of Reqnroll's list has run, the collected errors are thrown from it: one
    /// as it was, several as an <see cref="AggregateException"/>. From there Reqnroll handles the failure as always: it
    /// records the error and the scenario's status and fails the test.
    /// </remarks>
    internal sealed class RunAllAfterScenarioHooksEngine(
        IStepFormatter stepFormatter,
        ITestTracer testTracer,
        IErrorProvider errorProvider,
        IStepArgumentTypeConverter stepArgumentTypeConverter,
        ReqnrollConfiguration reqnrollConfiguration,
        IEnvironmentOptions environmentOptions,
        IBindingRegistry bindingRegistry,
        IUnitTestRuntimeProvider unitTestRuntimeProvider,
        IContextManager contextManager,
        IStepDefinitionMatchService stepDefinitionMatchService,
        IAsyncBindingInvoker bindingInvoker,
        IObsoleteStepHandler obsoleteStepHandler,
        IAnalyticsRuntimeTelemetryService analyticsRuntimeTelemetryService,
        IRuntimePluginTestExecutionLifecycleEventEmitter runtimePluginTestExecutionLifecycleEventEmitter,
        ITestThreadExecutionEventPublisher testThreadExecutionEventPublisher,
        ITestPendingMessageFactory testPendingMessageFactory,
        ITestUndefinedMessageFactory testUndefinedMessageFactory,
        ITestObjectResolver testObjectResolver,
        ITestRunContext testRunContext)
        : TestExecutionEngine(
            stepFormatter, testTracer, errorProvider, stepArgumentTypeConverter, reqnrollConfiguration, environmentOptions,
            bindingRegistry, unitTestRuntimeProvider, contextManager, stepDefinitionMatchService, bindingInvoker,
            obsoleteStepHandler, analyticsRuntimeTelemetryService, runtimePluginTestExecutionLifecycleEventEmitter,
            testThreadExecutionEventPublisher, testPendingMessageFactory, testUndefinedMessageFactory, testObjectResolver,
            testRunContext)
    {
        private readonly IBindingRegistry _bindingRegistry = bindingRegistry;
        private readonly IContextManager _contextManager = contextManager;
        private readonly List<Exception> _afterScenarioErrors = [];

        protected override async Task FireScenarioEventsAsync(HookType bindingEvent)
        {
            if (bindingEvent != HookType.AfterScenario)
            {
                await base.FireScenarioEventsAsync(bindingEvent);
                return;
            }

            _afterScenarioErrors.Clear();
            await base.FireScenarioEventsAsync(bindingEvent);
            if (_afterScenarioErrors.Count > 0)
                throw new InvalidOperationException(
                    "Ohirok.Hooks: [AfterScenario] hooks failed but the last of them was not recognised, so their errors were not reported to Reqnroll. Please open an issue.",
                    Combine([.. _afterScenarioErrors]));
        }

        public override async Task InvokeHookAsync(IAsyncBindingInvoker invoker, IHookBinding hookBinding, HookType hookType)
        {
            if (hookType != HookType.AfterScenario)
            {
                await base.InvokeHookAsync(invoker, hookBinding, hookType);
                return;
            }

            try
            {
                await base.InvokeHookAsync(invoker, hookBinding, hookType);
            }
            catch (Exception error)
            {
                _afterScenarioErrors.Add(error);
            }

            if (_afterScenarioErrors.Count == 0 || !IsLastAfterScenarioHook(hookBinding))
                return;

            var errors = _afterScenarioErrors.ToArray();
            _afterScenarioErrors.Clear();
            ExceptionDispatchInfo.Capture(Combine(errors)).Throw();
        }

        private static Exception Combine(Exception[] errors) =>
            errors.Length == 1
                ? errors[0]
                : new AggregateException(
                    $"{errors.Length} [AfterScenario] hooks failed: " + string.Join("; ", errors.Select(e => $"{e.GetType().Name}: {e.Message}")),
                    errors);

        /// <summary>Whether the hook is the last one Reqnroll runs for this scenario, from the list Reqnroll builds:
        /// the hooks of the type whose scope matches, one per method, ordered by <see cref="IHookBinding.HookOrder"/>.</summary>
        private bool IsLastAfterScenarioHook(IHookBinding hookBinding)
        {
            var stepContext = new StepContext(_contextManager.FeatureContext?.FeatureInfo, _contextManager.ScenarioContext?.ScenarioInfo);
            var last = _bindingRegistry.GetHooks(HookType.AfterScenario)
                .Where(hook => !hook.IsScoped || hook.BindingScope.Match(stepContext, out _))
                .GroupBy(hook => hook.Method)
                .Select(group => group.First())
                .OrderBy(hook => hook.HookOrder)
                .LastOrDefault();
            return ReferenceEquals(last, hookBinding);
        }
    }
}
