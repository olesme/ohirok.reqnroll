using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Retry.Attributes;
using Ohirok.Retry.Core;
using Reqnroll;
using Showcase.Domain;

namespace Showcase.Steps;

[Binding]
public sealed class Hooks(ScenarioContext scenario, IReqnrollOutputHelper output)
{
    [BeforeScenario(Order = 0)]
    public void Environment() => output.WriteLine($"Running against build {ShowcaseBuild.Number} of tea-shop.example");

    // Several hooks around each scenario of one feature, most of them leaving nothing behind: the report names how
    // many ran and shows the ones worth reading, each at its place in the run order.
    [BeforeScenario("gherkin", Order = 10)]
    public void OpenSession() { }

    [BeforeScenario("gherkin", Order = 20)]
    public void SeedCatalogue() { }

    [AfterScenario("gherkin", Order = 10)]
    public void CloseSession() { }

    [AfterScenario("gherkin", Order = 20)]
    public void ClearCart() { }

    [AfterScenario("gherkin", Order = 30)]
    public void ReleaseStock() { }

    [AfterScenario("gherkin", Order = 40)]
    public void DumpAuditLog() => output.WriteLine("Audit log: 3 entries written for this scenario");

    [AfterScenario("gherkin", Order = 50)]
    public void ResetClock() { }

    [AfterScenario("gherkin", Order = 60)]
    public void ReturnToPool() { }

    [BeforeStep("gherkin")]
    public void StartStepTimer() { }

    [AfterStep("outline")]
    public void TraceStep() => output.WriteLine($"Step finished: {scenario.StepContext.StepInfo.Text}");

    /// <summary>A teardown that fails: the report shows the failing After hook on a scenario whose steps all passed.</summary>
    [AfterScenario("teardown-bug")]
    public void CleanUpTestData() =>
        throw new IOException("Could not delete the test customer: the database connection was closed.");

    /// <summary>The warehouse API is down in build 3: this hook fails, and the report shows every scenario of the
    /// feature failed by it, as the runner does.</summary>
    [BeforeFeature("warehouse")]
    public static void ConnectToWarehouse()
    {
        if (ShowcaseBuild.Number == 3)
            throw new System.Net.Http.HttpRequestException("Warehouse API is unreachable: 503 Service Unavailable.");
    }

    /// <summary>In build 2 the warehouse session does not close: the runner keeps the scenarios passed and reports the
    /// fixture's teardown error; the report shows the hook on the feature and on the front page.</summary>
    [AfterFeature("warehouse")]
    public static void DisconnectFromWarehouse()
    {
        if (ShowcaseBuild.Number == 2)
            throw new TimeoutException("The warehouse session did not close within 30 s.");
    }

    /// <summary>Retry hooks see every retry; here each one leaves a note in the report.</summary>
    [OnRetry]
    public void NoteRetry(RetryContext retry) =>
        output.EmbedWarning($"{retry.Type} retry {retry.Repeat} of {retry.MaxRetries} after: {retry.LastException?.Message}");
}

/// <summary>Two bindings for the same step text, so the step is ambiguous - one of the report's step statuses.</summary>
[Binding]
public sealed class AmbiguousSteps
{
    [When("the cart is emptied")]
    public void EmptyCart() { }

    [When(@"the cart is (.*)")]
    public void ChangeCart(string _) { }
}
