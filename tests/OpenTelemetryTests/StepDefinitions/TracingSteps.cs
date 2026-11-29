using System.Collections.Concurrent;
using System.Diagnostics;
using Ohirok.Telemetry;
using Reqnroll;
using Shouldly;

namespace OpenTelemetryTests.StepDefinitions;

/// <summary>Records every span of the plugin and of the tests' own activity source, from the start of the run.</summary>
public static class SpanRecorder
{
    public static readonly ActivitySource App = new("Tests.App");
    private static readonly ConcurrentQueue<Activity> Started = new();

    static SpanRecorder()
    {
        ActivitySource.AddActivityListener(new ActivityListener
        {
            ShouldListenTo = source => source.Name is OhirokTracing.ActivitySourceName or "Tests.App" or "System.Net.Http",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = Started.Enqueue
        });
    }

    /// <summary>Subscribes when the test assembly loads, before any test: a runner that listens to activities itself
    /// (TUnit does) lets the plugin start the run span before a [BeforeTestRun] hook could subscribe.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Listen() { }

    public static IReadOnlyList<Activity> All => [.. Started];
}

[Binding]
public sealed class TracingSteps(ScenarioContext scenario)
{
    private static readonly ConcurrentDictionary<string, int> Attempts = new();

    [BeforeScenario("hook_span")]
    public void WorkInAHook()
    {
        using var _ = SpanRecorder.App.StartActivity("work in a hook");
    }

    private static readonly AsyncLocal<string?> FromHook = new();

    /// <summary>Reqnroll carries a hook's AsyncLocal values to the steps; the tracing link must not get in the way.</summary>
    [BeforeScenario("async_local")]
    public void PutIntoAsyncLocal() => FromHook.Value = "set by the hook";

    [Then("the step sees the value the hook put into an AsyncLocal")]
    public void SeesAsyncLocal() => FromHook.Value.ShouldBe("set by the hook");

    [Given("a step that does nothing")]
    public void Nothing() { }

    [When("the step starts an activity of its own")]
    public void WorkInAStep()
    {
        using var _ = SpanRecorder.App.StartActivity("work in a step");
    }

    [When("the step calls a local HTTP endpoint")]
    public async Task CallsHttp()
    {
        var port = FreePort();
        using var listener = new System.Net.HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        var received = listener.GetContextAsync();
        using (var client = new HttpClient())
        {
            var response = client.GetAsync($"http://localhost:{port}/ping");
            var context = await received;
            scenario["traceparent"] = context.Request.Headers["traceparent"];
            context.Response.StatusCode = 200;
            context.Response.Close();
            (await response).EnsureSuccessStatusCode();
        }
    }

    /// <summary>HttpClient starts a span of its own for the request (activity source System.Net.Http) under the current
    /// one, and sends that span as the parent: it must be under the step's span.</summary>
    [Then("the endpoint received a traceparent of this scenario's trace, from the step span")]
    public void TraceparentFromStep()
    {
        var traceparent = scenario["traceparent"] as string;
        traceparent.ShouldNotBeNull("the request carried no traceparent");
        var parts = traceparent.Split('-');
        var step = ChildOf(ScenarioSpan(), "When the step calls a local HTTP endpoint");
        step.ShouldNotBeNull();
        parts[1].ShouldBe(step.TraceId.ToHexString());
        var request = SpanRecorder.All.SingleOrDefault(a => a.SpanId.ToHexString() == parts[2]);
        request.ShouldNotBeNull("the traceparent's span was not recorded");
        request.Source.Name.ShouldBe("System.Net.Http");
        request.ParentSpanId.ShouldBe(step.SpanId);
    }

    private static int FreePort()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    [When("the step fails on the first attempt")]
    public void FailsFirst()
    {
        if (Attempts.AddOrUpdate(scenario.ScenarioInfo.Title, 1, (_, n) => n + 1) == 1)
            throw new InvalidOperationException("first attempt fails");
    }

    [Then("the step {string} is a span under this scenario")]
    public void StepIsUnderScenario(string name) => ChildOf(ScenarioSpan(), name).ShouldNotBeNull();

    [Then("the hook {string} is a span under this scenario")]
    public void HookIsUnderScenario(string name) => ChildOf(ScenarioSpan(), name).ShouldNotBeNull();

    [Then("the scenario span is under the feature span, which is under the run span")]
    public void ScenarioFeatureRun()
    {
        var all = SpanRecorder.All;
        var scenarioSpan = ScenarioSpan();
        var feature = all.SingleOrDefault(a => a.SpanId == scenarioSpan.ParentSpanId)
                      ?? throw new InvalidOperationException($"The parent {scenarioSpan.ParentSpanId} of '{scenarioSpan.DisplayName}' was not recorded. Spans: "
                          + string.Join("; ", all.Select(a => $"{a.DisplayName} [{a.SpanId} <- {a.ParentSpanId}]")));
        feature.DisplayName.ShouldBe("Feature: Tracing");
        feature.GetTagItem("test.suite.name").ShouldBe("Tracing");
        var run = all.SingleOrDefault(a => a.SpanId == feature.ParentSpanId)
                  ?? throw new InvalidOperationException($"The parent {feature.ParentSpanId} of '{feature.DisplayName}' was not recorded.");
        run.DisplayName.ShouldBe("Reqnroll test run");
        run.ParentSpanId.ShouldBe(default);
        scenarioSpan.TraceId.ShouldBe(run.TraceId);
    }

    [Then("the activity {string} is under the step {string}")]
    [Then("the activity {string} is under the hook {string}")]
    public void ActivityIsUnder(string activity, string parentName)
    {
        var parent = ChildOf(ScenarioSpan(), parentName);
        parent.ShouldNotBeNull($"no span '{parentName}' under the scenario");
        SpanRecorder.All.ShouldContain(a => a.Source.Name == "Tests.App" && a.DisplayName == activity && a.ParentSpanId == parent!.SpanId,
            $"'{activity}' is not under '{parentName}' [{parent!.SpanId}]. Recorded: "
            + string.Join("; ", SpanRecorder.All.Where(a => a.TraceId == parent.TraceId || a.Source.Name == "Tests.App")
                .Select(a => $"{a.DisplayName} [{a.SpanId} <- {a.ParentSpanId}]")));
    }

    [Then("the scenario span has the attribute {string} {string}")]
    public void ScenarioAttribute(string name, string value) => ScenarioSpan().GetTagItem(name)?.ToString().ShouldBe(value);

    /// <summary>What the scenario wrote to its output, collected from Reqnroll's OutputAddedEvent (one subscription per
    /// test thread).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> Subscribed = new();
    private static readonly ConcurrentDictionary<ScenarioInfo, ConcurrentQueue<string>> Outputs = new();

    [BeforeScenario(Order = -1000)]
    public void CollectOutput()
    {
        var events = scenario.ScenarioContainer.Resolve<Reqnroll.Events.ITestThreadExecutionEventPublisher>();
        lock (Subscribed)
        {
            if (Subscribed.TryGetValue(events, out _)) return;
            Subscribed.Add(events, events);
        }
        events.AddHandler<Reqnroll.Events.OutputAddedEvent>(e =>
        {
            if (e.ScenarioInfo != null) Outputs.GetOrAdd(e.ScenarioInfo, _ => new()).Enqueue(e.Text);
        });
    }

    [Then("the output has one link to this scenario's trace")]
    public void OneTraceLink()
    {
        var span = ScenarioSpan();
        var expected = $"https://traces.example/trace/{span.TraceId.ToHexString()}?span={span.SpanId.ToHexString()}";
        var links = (Outputs.TryGetValue(scenario.ScenarioInfo, out var texts) ? texts.ToList() : [])
            .Where(t => t.Contains("Trace of this scenario")).ToList();
        links.Count.ShouldBe(1, "one link per scenario, written by its first step");
        links[0].ShouldContain($"href=\"{System.Net.WebUtility.HtmlEncode(expected)}\"");
    }

    [Then("the first attempt's step span failed with {string}")]
    public void FirstAttemptFailed(string message)
    {
        var failed = SpanRecorder.All.Where(a => a.DisplayName == "When the step fails on the first attempt"
                                                && a.Status == ActivityStatusCode.Error
                                                && a.TraceId == ScenarioSpan().TraceId).ToList();
        failed.Count.ShouldBe(1, "the first attempt's step span, failed");
        var exception = failed[0].Events.Single(e => e.Name == "exception");
        exception.Tags.Single(t => t.Key == "exception.message").Value.ShouldBe(message);
    }

    /// <summary>This scenario's span: the latest one started with its name (a retried scenario has one per attempt).</summary>
    private Activity ScenarioSpan() =>
        SpanRecorder.All.Last(a => a.Source.Name == OhirokTracing.ActivitySourceName && a.DisplayName == "Scenario: " + scenario.ScenarioInfo.Title);

    private static Activity? ChildOf(Activity parent, string name) =>
        SpanRecorder.All.LastOrDefault(a => a.ParentSpanId == parent.SpanId && a.DisplayName == name);
}
