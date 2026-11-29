using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.Reporting.Merging;
using Ohirok.Reporting.Model;
using Reqnroll.Formatters.PayloadProcessing;

namespace Ohirok.Reporting.Combine.Tests
{
    /// <summary>
    /// Feature and test-run hooks run outside scenarios; Reqnroll reports all of them as test-run hooks. The report sorts
    /// them by where they ran, keeps scenario statuses as the runner reports them, and shows the hooks on the feature or
    /// the run.
    /// </summary>
    [TestFixture]
    public class RunLevelHookTests
    {
        private string _workDir = null!;

        [SetUp]
        public void SetUp()
        {
            _workDir = Path.Combine(Path.GetTempPath(), "ohirok-runhooks-" + Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(_workDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_workDir, recursive: true); } catch { /* best-effort cleanup */ }
        }

        [Test]
        public void AFailedBeforeTestRunHook_IsARunHook_AndTheRunHasNoFeatures()
        {
            var run = Load(new Stream()
                .Hook("h-start", "Setup", "StartServer", HookType.BEFORE_TEST_RUN)
                .RunHook("h-start", "The server did not start")
                .Hook("h-stop", "Setup", "StopServer", HookType.AFTER_TEST_RUN)
                .RunHook("h-stop"));

            Assert.That(Features(run.Root), Is.Empty, "Reqnroll starts no feature after a failed BeforeTestRun hook.");
            Assert.That(run.Hooks.Select(h => (h.Type, h.SourceReference, h.Status, h.ErrorMessage)), Is.EqualTo(new[]
            {
                ("BeforeTestRun", "Setup.StartServer", ReportStatus.Failed, (string?)"The server did not start"),
                ("AfterTestRun", "Setup.StopServer", ReportStatus.Passed, (string?)null)
            }));
        }

        [Test]
        public void AFailedAfterFeatureHook_IsShownOnItsFeature_AndLeavesItsScenarioPassed()
        {
            var run = Load(new Stream()
                .Hook("h-af", "Hooks", "CloseBrowser", HookType.AFTER_TEST_RUN, tagExpression: "@ui")
                .Hook("h-atr", "Hooks", "Report", HookType.AFTER_TEST_RUN)
                .Feature("A")
                .RunHook("h-af", "The browser crashed")
                .Feature("B")
                .RunHook("h-atr"));

            var a = Features(run.Root).Single(f => f.Name == "Feature A");
            Assert.That(a.Scenarios.Single().Status, Is.EqualTo(ReportStatus.Passed), "The runner keeps the test passed.");
            Assert.That(a.Hooks.Select(h => (h.Type, h.Status, h.ErrorMessage)),
                Is.EqualTo(new[] { ("AfterFeature", ReportStatus.Failed, (string?)"The browser crashed") }));
            Assert.That(Features(run.Root).Single(f => f.Name == "Feature B").Hooks, Is.Empty);
            Assert.That(run.Hooks.Single().Type, Is.EqualTo("AfterTestRun"));
        }

        [Test]
        public void AnUntaggedAfterHookThatRanAfterEveryFeature_IsAnAfterFeatureHook()
        {
            var run = Load(new Stream()
                .Hook("h-af", "Hooks", "ResetDatabase", HookType.AFTER_TEST_RUN)
                .Feature("A").RunHook("h-af")
                .Feature("B").RunHook("h-af", "Could not reset the database"));

            Assert.That(run.Hooks, Is.Empty);
            Assert.That(Features(run.Root).Single(f => f.Name == "Feature B").Hooks.Single().Type, Is.EqualTo("AfterFeature"));
            Assert.That(Features(run.Root).Single(f => f.Name == "Feature A").Hooks.Single().Status, Is.EqualTo(ReportStatus.Passed));
        }

        [Test]
        public void AnUntaggedAfterHookAtTheEndOfASingleFeatureRun_IsLabelledAsEither()
        {
            var run = Load(new Stream()
                .Hook("h-after", "Hooks", "CleanUp", HookType.AFTER_TEST_RUN)
                .Feature("A")
                .RunHook("h-after", "Clean-up failed"));

            Assert.That(run.Hooks.Single().Type, Is.EqualTo("AfterFeature or AfterTestRun"));
        }

        [Test]
        public void APassedBeforeFeatureHook_IsShownOnTheFeatureItOpened()
        {
            var run = Load(new Stream()
                .Hook("h-bf", "Hooks", "OpenBrowser", HookType.BEFORE_TEST_RUN, tagExpression: "@ui")
                .FeatureDocument("A").RunHook("h-bf").FeatureTests("A"));

            var a = Features(run.Root).Single();
            Assert.That(a.Hooks.Select(h => (h.Type, h.Status)), Is.EqualTo(new[] { ("BeforeFeature", ReportStatus.Passed) }));
            Assert.That(a.Scenarios.Single().Hooks, Is.Empty, "A passed feature hook is not copied onto scenarios.");
        }

        [Test]
        public void ARerunsHooksOutsideScenarios_AreKeptNextToTheBaseRuns()
        {
            var basePath = Write("base.ndjson", new Stream()
                .Hook("h-af", "Hooks", "CloseBrowser", HookType.AFTER_TEST_RUN, tagExpression: "@ui")
                .Hook("h-atr", "Hooks", "Report", HookType.AFTER_TEST_RUN)
                .Feature("A").RunHook("h-af", "The browser crashed").Feature("B").RunHook("h-atr"));
            var rerunPath = Write("rerun.ndjson", new Stream()
                .Hook("h-af", "Hooks", "CloseBrowser", HookType.AFTER_TEST_RUN, tagExpression: "@ui")
                .Hook("h-atr", "Hooks", "Report", HookType.AFTER_TEST_RUN)
                .Feature("A").RunHook("h-af").Feature("B").RunHook("h-atr", "The report upload failed"));

            var run = ReportRunCombiner.Combine([("run", new List<string> { basePath, rerunPath })]).Project.Runs.Single();

            Assert.That(Features(run.Root).Single(f => f.Name == "Feature A").Hooks.Select(h => h.Status),
                Is.EqualTo(new[] { ReportStatus.Failed, ReportStatus.Passed }));
            Assert.That(run.Hooks.Select(h => h.Status), Is.EqualTo(new[] { ReportStatus.Passed, ReportStatus.Failed }));
        }

        private ReportRun Load(Stream stream) =>
            ReportRunCombiner.Combine([("run", new List<string> { Write("run.ndjson", stream) })]).Project.Runs.Single();

        private string Write(string name, Stream stream)
        {
            var path = Path.Combine(_workDir, name);
            File.WriteAllLines(path, stream.Build().Select(NdjsonSerializer.Serialize));
            return path;
        }

        private static IEnumerable<ReportFeature> Features(ReportFolder folder) =>
            folder.Features.Concat(folder.Subfolders.SelectMany(Features));

        /// <summary>A message stream in the order Reqnroll writes it: a feature's documents when it starts, then its tests.</summary>
        private sealed class Stream
        {
            private static readonly Timestamp Zero = new(0, 0);
            private readonly List<Envelope> _envelopes = [Envelope.Create(new TestRunStarted(Zero, "trs"))];
            private int _runHookCount;

            public Stream Hook(string id, string className, string methodName, HookType type, string? tagExpression = null)
            {
                _envelopes.Add(Envelope.Create(new Hook(id, null,
                    new SourceReference(null, new JavaMethod("Tests." + className, methodName, []), null, null), tagExpression, type)));
                return this;
            }

            public Stream RunHook(string hookId, string? error = null)
            {
                var startedId = "trhs-" + _runHookCount++;
                _envelopes.Add(Envelope.Create(new TestRunHookStarted(startedId, "trs", hookId, null, Zero)));
                _envelopes.Add(Envelope.Create(new TestRunHookFinished(startedId,
                    new TestStepResult(new Duration(0, 0), error, error == null ? TestStepResultStatus.PASSED : TestStepResultStatus.FAILED, null), Zero)));
                return this;
            }

            public Stream Feature(string key) => FeatureDocument(key).FeatureTests(key);

            public Stream FeatureDocument(string key)
            {
                var uri = $"Features/{key}.feature";
                var scenario = new Scenario(new Location(1, null), [], "Scenario", "Scenario " + key, "",
                    [new Step(new Location(2, null), "Given ", StepKeywordType.CONTEXT, "a step", null, null, "step-" + key)], [], "scenario-" + key);
                _envelopes.Add(Envelope.Create(new GherkinDocument(uri,
                    new Feature(new Location(1, null), [], "en", "Feature", "Feature " + key, "", [new FeatureChild(null, null, scenario)]), [])));
                _envelopes.Add(Envelope.Create(new Pickle("pickle-" + key, uri, "Scenario " + key, "en",
                    [new PickleStep(null, ["step-" + key], "pickle-step-" + key, PickleStepType.CONTEXT, "a step")], [], ["scenario-" + key])));
                return this;
            }

            public Stream FeatureTests(string key)
            {
                _envelopes.Add(Envelope.Create(new TestCase("tc-" + key, "pickle-" + key, [new TestStep(null, "ts-" + key, "pickle-step-" + key, [], [])], "trs")));
                _envelopes.Add(Envelope.Create(new TestCaseStarted(0, "tcs-" + key, "tc-" + key, null, Zero)));
                _envelopes.Add(Envelope.Create(new TestStepStarted("tcs-" + key, "ts-" + key, Zero)));
                _envelopes.Add(Envelope.Create(new TestStepFinished("tcs-" + key, "ts-" + key,
                    new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), Zero)));
                _envelopes.Add(Envelope.Create(new TestCaseFinished("tcs-" + key, Zero, willBeRetried: false)));
                return this;
            }

            public List<Envelope> Build() => [.. _envelopes, Envelope.Create(new TestRunFinished("", true, Zero, null, "trs"))];
        }
    }
}
