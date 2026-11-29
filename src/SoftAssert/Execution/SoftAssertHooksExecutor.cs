using Ohirok.CustomBindings;
using Ohirok.SoftAssert.Core;
using Reqnroll.BoDi;

namespace Ohirok.SoftAssert.Execution
{
    /// <summary>Runs the soft-assert hooks of an event through the SDK's <see cref="CustomHookRunner"/>.</summary>
    internal static class SoftAssertHooksExecutor
    {
        public static Task ExecuteAsync(
            ICustomBindingProvider provider,
            SoftAssertContext ctx,
            string eventKey,
            IObjectContainer container)
            => CustomHookRunner.RunAsync(provider, eventKey, container, ctx, () => BuildStates(ctx));

        private static string[] BuildStates(SoftAssertContext ctx)
        {
            var list = new List<string>(ctx.AllTags.Length * 2 + ctx.Hashtags.Length * 2 + 10);
            CustomHookStates.AddTags(list, ctx.AllTags, '@');
            CustomHookStates.AddTags(list, ctx.Hashtags, '#');
            CustomHookStates.AddException(list, ctx.Error);
            return [.. list];
        }
    }
}
