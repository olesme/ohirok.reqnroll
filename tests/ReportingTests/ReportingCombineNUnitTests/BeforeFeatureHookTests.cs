using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.Reporting.Merging;
using Ohirok.Reporting.Model;
using Reqnroll.Formatters.PayloadProcessing;

namespace Ohirok.Reporting.Combine.Tests
{
    /// <summary>
    /// A failing [BeforeFeature] hook fails every test of the feature in the runner, but Reqnroll writes no test case for
    /// them: only the feature's documents and a failed test-run hook (Cucumber Messages have no feature hooks). The report
    /// must show those scenarios failed by the hook, not as Not run.
    /// </summary>
    [TestFixture]
    public class BeforeFeatureHookTests
    {
        private string _workDir = null!;

        [SetUp]
        public void SetUp()
        {
            _workDir = Path.Combine(Path.GetTempPath(), "ohirok-beforefeature-" + Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(_workDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_workDir, recursive: true); } catch { /* best-effort cleanup */ }
        }

        [Test]
        public void ScenariosOfAFeatureWhoseBeforeFeatureHookFailed_AreFailedByThatHook()
        {
            var features = Load();
            var broken = features.Single(f => f.Name == "Broken feature").Scenarios.Single(s => s.Name == "Runs");

            Assert.That(broken.Status, Is.EqualTo(ReportStatus.Failed), "The runner fails this test with the hook's error.");
            var hook = broken.FinalAttempt!.Hooks.Single();
            Assert.That(hook.Type, Is.EqualTo("BeforeFeature"));
            Assert.That(hook.Status, Is.EqualTo(ReportStatus.Failed));
            Assert.That(hook.ErrorMessage, Is.EqualTo("The database is down"));
            Assert.That(hook.SourceReference, Is.EqualTo("DatabaseHooks.OpenDatabase"));
            Assert.That(broken.FinalAttempt.Steps.Select(s => (s.Keyword, s.Text, s.Status)),
                Is.EqualTo(new[] { ("Given", "a step", ReportStatus.Skipped) }));
        }

        [Test]
        public void AnIgnoredScenarioOfThatFeature_StaysNotRun()
        {
            var ignored = Load().Single(f => f.Name == "Broken feature").Scenarios.Single(s => s.Name == "Ignored");

            Assert.That(ignored.Status, Is.EqualTo(ReportStatus.NotRun));
        }

        [Test]
        public void AFeatureThatRan_IsNotAffected()
        {
            var ok = Load().Single(f => f.Name == "Working feature").Scenarios.Single();

            Assert.That(ok.Status, Is.EqualTo(ReportStatus.Passed));
            Assert.That(ok.FinalAttempt!.Hooks, Is.Empty);
        }

        private List<ReportFeature> Load()
        {
            var path = Path.Combine(_workDir, "run.ndjson");
            File.WriteAllLines(path, BuildEnvelopes().Select(NdjsonSerializer.Serialize));
            var root = ReportRunCombiner.Combine([("run", new List<string> { path })]).Project.Runs[0].Root;
            return [.. AllFeatures(root)];
        }

        private static IEnumerable<ReportFeature> AllFeatures(ReportFolder folder) =>
            folder.Features.Concat(folder.Subfolders.SelectMany(AllFeatures));

        private static List<Envelope> BuildEnvelopes()
        {
            var zero = new Timestamp(0, 0);
            var envelopes = new List<Envelope>
            {
                Envelope.Create(new TestRunStarted(zero, "trs")),
                Envelope.Create(new Hook("hook-db", "OpenDatabase",
                    new SourceReference(null, new JavaMethod("Tests.Tests.DatabaseHooks", "OpenDatabase", []), null, null), "@db", HookType.BEFORE_TEST_RUN))
            };

            // A feature that runs normally.
            const string okUri = "Features/Working.feature";
            envelopes.Add(Envelope.Create(Document(okUri, "Working feature", [], ("ok", "Passes", []))));
            envelopes.Add(Envelope.Create(Pickle(okUri, "ok", "Passes", [])));
            envelopes.Add(Envelope.Create(new TestCase("tc-ok", "pickle-ok", [new TestStep(null, "ts-ok", "pickle-step-ok", [], [])], "trs")));
            envelopes.Add(Envelope.Create(new TestCaseStarted(0, "tcs-ok", "tc-ok", null, zero)));
            envelopes.Add(Envelope.Create(new TestStepStarted("tcs-ok", "ts-ok", zero)));
            envelopes.Add(Envelope.Create(new TestStepFinished("tcs-ok", "ts-ok", new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero)));
            envelopes.Add(Envelope.Create(new TestCaseFinished("tcs-ok", zero, willBeRetried: false)));

            // A feature whose BeforeFeature hook fails: its documents, then the failed test-run hook, and no test cases.
            const string brokenUri = "Features/Broken.feature";
            envelopes.Add(Envelope.Create(Document(brokenUri, "Broken feature", ["@db"], ("run", "Runs", []), ("ign", "Ignored", ["@ignore"]))));
            envelopes.Add(Envelope.Create(Pickle(brokenUri, "run", "Runs", ["@db"])));
            envelopes.Add(Envelope.Create(Pickle(brokenUri, "ign", "Ignored", ["@db", "@ignore"])));
            envelopes.Add(Envelope.Create(new TestRunHookStarted("trhs-db", "trs", "hook-db", null, zero)));
            envelopes.Add(Envelope.Create(new TestRunHookFinished("trhs-db",
                new TestStepResult(new Duration(0, 0), "The database is down", TestStepResultStatus.FAILED,
                    new Io.Cucumber.Messages.Types.Exception("InvalidOperationException", "The database is down", "   at DatabaseHooks.OpenDatabase()")), zero)));

            envelopes.Add(Envelope.Create(new TestRunFinished("", false, zero, null, "trs")));
            return envelopes;
        }

        private static GherkinDocument Document(string uri, string name, string[] featureTags, params (string Id, string Name, string[] Tags)[] scenarios)
        {
            var children = scenarios.Select(s => new FeatureChild(null, null, new Scenario(new Location(1, null),
                [.. s.Tags.Select(t => new Tag(new Location(1, null), t, "tag-" + s.Id + t))], "Scenario", s.Name, "",
                [new Step(new Location(2, null), "Given ", StepKeywordType.CONTEXT, "a step", null, null, "step-" + s.Id)], [], "scenario-" + s.Id))).ToList();
            var feature = new Feature(new Location(1, null), [.. featureTags.Select(t => new Tag(new Location(1, null), t, "ftag-" + uri + t))],
                "en", "Feature", name, "", children);
            return new GherkinDocument(uri, feature, []);
        }

        private static Pickle Pickle(string uri, string id, string name, string[] tags) =>
            new("pickle-" + id, uri, name, "en", [new PickleStep(null, ["step-" + id], "pickle-step-" + id, PickleStepType.CONTEXT, "a step")],
                [.. tags.Select(t => new PickleTag(t, "tag-" + id + t))], ["scenario-" + id]);
    }
}
