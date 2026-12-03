using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll.Bindings;
using Reqnroll.Infrastructure;

namespace Ohirok.PluginChains.Common
{
    /// <summary>
    /// A value that belongs to one binding call: set it in a binding-invoker link, and the binding method and the hooks
    /// run within that call read it, also when several calls run at once. A plain <see cref="AsyncLocal{T}"/> does not
    /// reach them, as Reqnroll runs every binding in an execution context of the scenario. Needs
    /// <c>CustomBindingsBootstrap.Setup</c> in the runtime plugin.
    /// </summary>
    public sealed class CallLocal<T> : ICallLocal where T : class
    {
        private readonly AsyncLocal<T?> _value = new();

        public CallLocal() => CallLocals.Add(this);

        public T? Value
        {
            get => _value.Value;
            set => _value.Value = value;
        }

        Action ICallLocal.Capture()
        {
            var value = _value.Value;
            return () => _value.Value = value;
        }
    }

    internal interface ICallLocal
    {
        /// <summary>An action that sets, wherever it runs, the value of the place it was captured in.</summary>
        Action Capture();
    }

    internal static class CallLocals
    {
        private static ICallLocal[] _all = [];
        private static readonly object Gate = new();

        public static void Add(ICallLocal local)
        {
            lock (Gate) _all = [.. _all, local];
        }

        public static ICallLocal[] All => _all;
    }

    // Carries the caller's values into the context Reqnroll runs the binding in, null included: that context is kept for
    // the next binding and must not keep a finished call's value.
    internal sealed class CallLocalDelegateInvoker(IBindingDelegateInvoker inner) : IBindingDelegateInvoker
    {
        public Task<object> InvokeDelegateAsync(Delegate bindingDelegate, object[] invokeArgs, ExecutionContextHolder executionContextHolder)
        {
            var locals = CallLocals.All;
            // No holder for hooks outside a scenario (test run, feature).
            if (locals.Length > 0 && executionContextHolder?.Value is { } context)
            {
                var set = new List<Action>(locals.Length);
                foreach (var local in locals) set.Add(local.Capture());
                ExecutionContext.Run(context.CreateCopy(), _ =>
                {
                    foreach (var apply in set) apply();
                    executionContextHolder!.Value = ExecutionContext.Capture();
                }, null);
            }

            return inner.InvokeDelegateAsync(bindingDelegate, invokeArgs, executionContextHolder);
        }
    }
}