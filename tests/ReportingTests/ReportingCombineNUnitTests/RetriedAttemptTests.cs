using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.Reporting.Merging;
using Ohirok.Reporting.Model;
using Reqnroll.Formatters.PayloadProcessing;

namespace Ohirok.Reporting.Combine.Tests
{
    /// <summary>
    /// An attempt is shown as it ran, not as the test case lists it. Reqnroll builds the test case from the first attempt
    /// and reports every firing of a step hook with the id of its first occurrence (reqnroll/Reqnroll#1083), so after a
    /// retry the test case has no slots for the hooks of a step the first attempt skipped.
    /// </summary>
    [TestFixture]
    public class RetriedAttemptTests
    {
        private string _workDir = null!;

        [SetUp]
        public void SetUp()
        {
            _workDir = Path.Combine(Path.GetTempPath(), "ohirok-retried-" + Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(_workDir);
        }

        [TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_workDir, recursive: true); } catch { /* best-effort cleanup */ }
        }

        [Test]
        public void TheStepHooksOfAStepTheFirstAttemptSkipped_AreShownOnTheAttemptThatRanIt()
        {
            var scenario = Load();

            var first = scenario.Attempts[0];
            Assert.That(first.Steps.Select(s => (s.Text, s.Status, s.BeforeHooks.Count, s.AfterHooks.Count)), Is.EqualTo(new[]
            {
                ("the operation fails once", ReportStatus.Failed, 1, 1),
                ("the result is checked", ReportStatus.Skipped, 0, 0)
            }));

            var second = scenario.Attempts[1];
            Assert.That(second.Steps.Select(s => (s.Text, s.Status, s.BeforeHooks.Count, s.AfterHooks.Count)), Is.EqualTo(new[]
            {
                ("the operation fails once", ReportStatus.Passed, 1, 1),
                ("the result is checked", ReportStatus.Passed, 1, 1)
            }));
            Assert.That(second.Steps[1].AfterHooks.Single().Attachments.Single().Body, Is.EqualTo("after the check"),
                "Each firing keeps its own output, though Reqnroll reports both firings with one id.");
        }

        private ReportScenario Load()
        {
            var path = Path.Combine(_workDir, "run.ndjson");
            File.WriteAllLines(path, BuildEnvelopes().Select(NdjsonSerializer.Serialize));
            var root = ReportRunCombiner.Combine([("run", new List<string> { path })]).Project.Runs.Single().Root;
            return root.Features.Concat(root.Subfolders.SelectMany(f => f.Features)).Single().Scenarios.Single();
        }

        private static List<Envelope> BuildEnvelopes()
        {
            const string uri = "Features/Retried.feature";
            var zero = new Timestamp(0, 0);
            var steps = new List<Step>
            {
                new Step(new Location(2, null), "When ", StepKeywordType.ACTION, "the operation fails once", null, null, "step-1"),
                new Step(new Location(3, null), "Then ", StepKeywordType.OUTCOME, "the result is checked", null, null, "step-2")
            };
            var scenario = new Scenario(new Location(1, null), [], "Scenario", "Retried", "", steps, [], "scenario-0");
            var feature = new Feature(new Location(1, null), [], "en", "Feature", "Retried feature", "", [new FeatureChild(null, null, scenario)]);
            var pickle = new Pickle("pickle-0", uri, "Retried", "en",
            [
                new PickleStep(null, ["step-1"], "ps-1", PickleStepType.ACTION, "the operation fails once"),
                new PickleStep(null, ["step-2"], "ps-2", PickleStepType.OUTCOME, "the result is checked")
            ], [], ["scenario-0"]);

            var envelopes = new List<Envelope>
            {
                Envelope.Create(new TestRunStarted(zero, "trs")),
                Envelope.Create(new GherkinDocument(uri, feature, [])),
                Envelope.Create(pickle),
                Envelope.Create(new Hook("h-before", null, new SourceReference(null, new JavaMethod("Hooks", "BeforeEachStep", []), null, null), null, HookType.BEFORE_TEST_STEP)),
                Envelope.Create(new Hook("h-after", null, new SourceReference(null, new JavaMethod("Hooks", "AfterEachStep", []), null, null), null, HookType.AFTER_TEST_STEP)),
                // Built from the first attempt: the hooks around the skipped second step never ran there, so no slots.
                Envelope.Create(new TestCase("tc", "pickle-0",
                [
                    new TestStep("h-before", "ts-b1", null, null, null),
                    new TestStep(null, "ts-1", "ps-1", [], []),
                    new TestStep("h-after", "ts-a1", null, null, null),
                    new TestStep(null, "ts-2", "ps-2", [], [])
                ], "trs"))
            };

            void Run(string started, long attempt, bool willBeRetried, params (string Id, TestStepResultStatus Status, string? Output)[] run)
            {
                envelopes.Add(Envelope.Create(new TestCaseStarted(attempt, started, "tc", null, zero)));
                foreach (var (id, status, output) in run)
                {
                    envelopes.Add(Envelope.Create(new TestStepStarted(started, id, zero)));
                    if (output != null)
                        envelopes.Add(Envelope.Create(new Attachment(output, AttachmentContentEncoding.IDENTITY, null, "text/x.cucumber.log+plain", null, started, id, null, null, null, zero)));
                    envelopes.Add(Envelope.Create(new TestStepFinished(started, id, new TestStepResult(new Duration(0, 0), null, status, null), zero)));
                }
                envelopes.Add(Envelope.Create(new TestCaseFinished(started, zero, willBeRetried)));
            }

            const TestStepResultStatus P = TestStepResultStatus.PASSED;
            Run("tcs-1", 0, true, ("ts-b1", P, null), ("ts-1", TestStepResultStatus.FAILED, null), ("ts-a1", P, null), ("ts-2", TestStepResultStatus.SKIPPED, null));
            // Both firings of each step hook are reported with the first occurrence's id.
            Run("tcs-2", 1, false, ("ts-b1", P, null), ("ts-1", P, null), ("ts-a1", P, "after the operation"),
                ("ts-b1", P, null), ("ts-2", P, null), ("ts-a1", P, "after the check"));

            envelopes.Add(Envelope.Create(new TestRunFinished("", true, zero, null, "trs")));
            return envelopes;
        }
    }
}
