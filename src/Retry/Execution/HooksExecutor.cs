using Ohirok.CustomBindings;
using Ohirok.Retry.Attributes;
using Ohirok.Retry.Core;
using Reqnroll.BoDi;

namespace Ohirok.Retry.Execution
{
    /// <summary>Runs the retry hooks of an event through the SDK's <see cref="CustomHookRunner"/>: those of the current
    /// retry type (<see cref="RetryHookAttribute.FilterByType"/>) whose filters match the retry's states.</summary>
    internal static class HooksExecutor
    {
        public static Task ExecuteAsync(
            ICustomBindingProvider provider,
            RetryContext ctx,
            string eventKey,
            IObjectContainer container)
            => CustomHookRunner.RunAsync(provider, eventKey, container, ctx, () => BuildStates(ctx),
                hook => hook.SourceAttribute is not RetryHookAttribute { FilterByType: { } type } || type == ctx.Type);

        private static string[] BuildStates(RetryContext ctx)
        {
            var list = new List<string>(ctx.AllTags.Length * 2 + ctx.Hashtags.Length * 2 + 20);
            CustomHookStates.AddTags(list, ctx.AllTags, '@');
            CustomHookStates.AddTags(list, ctx.Hashtags, '#');

            var typeName = ctx.Type.ToString().ToLowerInvariant();
            list.Add(typeName);
            list.Add($"type:{typeName}");

            if (ctx.Status != RetryStatus.None && ctx.Status != RetryStatus.Running)
            {
                var statusName = ctx.Status.ToString().ToLowerInvariant();
                list.Add(statusName);
                list.Add($"result:{statusName}");
                list.Add(ctx.IsSuccess ? "success" : "failure");
                list.Add(ctx.IsSuccess ? "pass" : "fail");
            }

            CustomHookStates.AddException(list, ctx.LastException);
            return [.. list];
        }
    }
}
