using Ohirok.SoftAssert.Core;
using Reqnroll;

namespace Ohirok.SoftAssert
{
    public static class Manager
    {
        public static void SetSoftStepMarker(ITestRunner testRunner, string[] hashtags)
        {
            var sc = testRunner.ScenarioContext;
            if (sc.TryGetValue<SoftAssertContext>(out _)) return;

            var ctx = SoftAssertContext.ForScenario(sc, hashtags);

            sc.ScenarioContainer.RegisterInstanceAs(ctx);
            sc.Set(ctx);
        }
    }
}
