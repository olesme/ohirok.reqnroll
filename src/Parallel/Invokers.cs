using System.Diagnostics;
using Ohirok.CustomBindings;
using Ohirok.PluginChains.Common.Reporting;
using Reqnroll;
using Reqnroll.Bindings;
using Reqnroll.BoDi;
using Reqnroll.Events;
using Reqnroll.Infrastructure;
using Reqnroll.Tracing;

namespace Ohirok.Parallel
{
    // What a deferred step needs where its binding method is finally called.
    internal sealed class DeferredCall(ParallelStepContext step, ExecutionContextHolder holder, Func<string, Task> hooks)
    {
        private static readonly AsyncLocal<DeferredCall?> Ambient = new();

        public static DeferredCall? Current
        {
            get => Ambient.Value;
            set => Ambient.Value = value;
        }

        public ParallelStepContext Step { get; } = step;
        public ExecutionContextHolder Holder { get; } = holder;
        public Func<string, Task> Hooks { get; } = hooks;
    }

    // A chain link around the binding invoker, outermost: a parallel step definition is called and not awaited. The call
    // runs on the scenario's thread through the other links, so they read their per-step markers in order, and leaves
    // that thread only at the binding method itself (ParallelDelegateInvoker).
    internal sealed class ParallelBindingInvoker(IAsyncBindingInvoker inner) : IAsyncBindingInvoker
    {
        public async Task<object> InvokeBindingAsync(IBinding binding, IContextManager contextManager, object[] arguments,
            ITestTracer testTracer, DurationHolder durationHolder)
        {
            // Hooks go through the same invoker as steps; only step definitions run in parallel or wait.
            if (binding is not IStepDefinitionBinding || contextManager.ScenarioContext is not { } scenario
                || DeferredCall.Current is not null)
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);

            var state = ParallelState.Of(scenario);
            var line = state.MarkedLine;
            state.MarkedLine = null;
            if (line is null && !HasParallelAttribute(binding))
            {
                await state.CompleteAsync(scenario);
                return await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, durationHolder);
            }

            var info = contextManager.StepContext.StepInfo;
            var step = new ParallelStepContext(info.Text, line ?? 0);
            var container = scenario.ScenarioContainer;
            // The container is not thread-safe: the step class is created here, on the scenario's thread.
            ResolveBindingInstance(binding, container);
            container.Resolve<IReqnrollOutputHelper>()
                .ReportDeferredStep(step.Id, $"[PARALLEL] queued '{step.Text}' at {step.QueuedAt:HH:mm:ss.fff}");

            var provider = container.Resolve<ICustomBindingProvider>();
            var tags = scenario.ScenarioInfo.CombinedTags;
            var call = new DeferredCall(step, OwnContext(container, step),
                eventKey => RunHooksAsync(state, provider, container, eventKey, step, tags));
            state.Running.Add((step, RunAsync(call, binding, contextManager, arguments, testTracer)));
            return null!;
        }

        // Runs synchronously up to the first await; what it sets in AsyncLocals stays inside it.
        private async Task RunAsync(DeferredCall call, IBinding binding, IContextManager contextManager, object[] arguments,
            ITestTracer testTracer)
        {
            DeferredCall.Current = call;
            ParallelStepContext.Current = call.Step;
            var watch = Stopwatch.StartNew();
            try
            {
                await inner.InvokeBindingAsync(binding, contextManager, arguments, testTracer, new DurationHolder());
                // What the step's outcome is, the whole chain decides: a link may have handled the binding's failure.
                call.Step.Error = null;
            }
            catch (Exception ex)
            {
                call.Step.Error = ex;
            }
            finally
            {
                call.Step.Duration = watch.Elapsed;
            }
        }

        private static bool HasParallelAttribute(IBinding binding)
            => binding.Method is Reqnroll.Bindings.Reflection.RuntimeBindingMethod method
                && method.MethodInfo.IsDefined(typeof(ParallelStepAttribute), false);

        private static void ResolveBindingInstance(IBinding binding, IObjectContainer container)
        {
            if (binding.Method is Reqnroll.Bindings.Reflection.RuntimeBindingMethod method && !method.MethodInfo.IsStatic
                && !method.MethodInfo.ReflectedType.Name.StartsWith("<", StringComparison.Ordinal))
                container.Resolve(method.MethodInfo.ReflectedType);
        }

        // A context of its own: what the previous binding left (Reqnroll's holder), plus the snapshot.
        private static ExecutionContextHolder OwnContext(IObjectContainer container, ParallelStepContext step)
        {
            var shared = container.Resolve<ExecutionContextHolder>().Value;
            var own = new ExecutionContextHolder();
            ExecutionContext.Run((shared ?? ExecutionContext.Capture()!).CreateCopy(), _ =>
            {
                ParallelStepContext.Current = step;
                own.Value = ExecutionContext.Capture();
            }, null);
            return own;
        }

        private static async Task RunHooksAsync(ParallelState state, ICustomBindingProvider provider,
            IObjectContainer container, string eventKey, ParallelStepContext step, string[] tags)
        {
            await state.Hooks.WaitAsync();
            try
            {
                await CustomHookRunner.RunAsync(provider, eventKey, container, step, () =>
                {
                    var states = new List<string>();
                    CustomHookStates.AddTags(states, tags, '@');
                    CustomHookStates.AddException(states, step.Error);
                    return [.. states];
                });
            }
            finally
            {
                state.Hooks.Release();
            }
        }
    }

    // Where a deferred step leaves the scenario's thread. Reqnroll runs every binding in the execution context kept in
    // the scenario's ExecutionContextHolder and writes it back; concurrent steps would share it, so each has its own.
    internal sealed class ParallelDelegateInvoker(IBindingDelegateInvoker inner) : IBindingDelegateInvoker
    {
        public Task<object> InvokeDelegateAsync(Delegate bindingDelegate, object[] invokeArgs, ExecutionContextHolder executionContextHolder)
        {
            if (DeferredCall.Current is not { } call)
                return inner.InvokeDelegateAsync(bindingDelegate, invokeArgs, executionContextHolder);

            return Task.Run(async () =>
            {
                ParallelStepContext.Current = call.Step;
                call.Step.Error = null; // a retried call starts over
                await call.Hooks(ParallelHookEvents.Before);
                var watch = Stopwatch.StartNew();
                object result = null!;
                Exception? failure = null;
                try
                {
                    result = await inner.InvokeDelegateAsync(bindingDelegate, invokeArgs, call.Holder);
                }
                catch (Exception ex)
                {
                    failure = ex is System.Reflection.TargetInvocationException { InnerException: { } real } ? real : ex;
                }

                // After hooks see the result, as AfterStep hooks do; their own failure is kept with the step's.
                call.Step.Duration = watch.Elapsed;
                call.Step.Error = failure;
                try
                {
                    await call.Hooks(ParallelHookEvents.After);
                }
                catch (Exception ex)
                {
                    failure = failure is null ? ex : new AggregateException(failure, ex);
                }

                if (failure is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                return result;
            });
        }
    }

    // Output written by a parallel step would land on whichever step is current by then, or be lost between steps. It is
    // held with the step and written with its result.
    internal sealed class ParallelOutputBuffer(ITestThreadExecutionEventPublisher inner) : ITestThreadExecutionEventPublisher
    {
        public void PublishEvent(IExecutionEvent executionEvent) => PublishEventAsync(executionEvent).GetAwaiter().GetResult();
        public void AddListener(IExecutionEventListener listener) => inner.AddListener(listener);
        public void AddListener(IAsyncExecutionEventListener listener) => inner.AddListener(listener);
        public void AddHandler<TEvent>(Action<TEvent> handler) where TEvent : IExecutionEvent => inner.AddHandler(handler);

        public Task PublishEventAsync(IExecutionEvent executionEvent)
        {
            if (ParallelStepContext.Current is { } step)
            {
                switch (executionEvent)
                {
                    case OutputAddedEvent output:
                        step.Hold(writer => writer.WriteLine(output.Text));
                        return Task.CompletedTask;
                    case AttachmentAddedEvent attachment:
                        step.Hold(writer => writer.AddAttachment(attachment.FilePath));
                        return Task.CompletedTask;
                }
            }

            return inner.PublishEventAsync(executionEvent);
        }
    }
}
