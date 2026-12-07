using Io.Cucumber.Messages.Types;
using NUnit.Framework;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Reporting.Model;
using Ohirok.Reporting.Parsing;

namespace Ohirok.Reporting.History.FileSystem.Tests
{
    /// <summary>Runs of steps and the output about them: what the report makes of the messages.</summary>
    [TestFixture]
    public class StepRunTests
    {
        [Test]
        public void AStepNamedByAStepMarkerRanInParallel()
        {
            var built = Build(("t0", ReportMarkers.WrapStep("1", "queued")));

            Assert.That(built.Steps.Select(s => s.RanInParallel), Is.EqualTo(new[] { true, false }));
        }

        [Test]
        public void TheResultOfAParallelStepIsShownOnThatStep()
        {
            var built = Build(
                ("t0", ReportMarkers.WrapStep("1", "queued")),
                ("hook", ReportMarkers.WrapStep("1", "passed after 20 ms", "passed", 20)));

            Assert.That(built.Steps[0].Attachments.Select(a => a.Body), Is.EqualTo(new[] { "queued", "passed after 20 ms" }));
            Assert.That(built.Hooks.SelectMany(h => h.Attachments), Is.Empty);
        }

        [Test]
        public void OutputWrittenBetweenStepsIsShownWhereItWasWritten()
        {
            var built = Build(
                ("hook", ReportMarkers.WrapAt(0, "before the first step")),
                ("hook", ReportMarkers.WrapAt(1, "between the steps")),
                ("hook", ReportMarkers.WrapAt(2, "after the last step")));

            Assert.That(built.OutputBeforeSteps.Select(a => a.Body), Is.EqualTo(new[] { "before the first step" }));
            Assert.That(built.Steps[0].OutputAfter.Select(a => a.Body), Is.EqualTo(new[] { "between the steps" }));
            Assert.That(built.Steps[1].OutputAfter.Select(a => a.Body), Is.EqualTo(new[] { "after the last step" }));
            Assert.That(built.Steps.SelectMany(s => s.Attachments), Is.Empty);
            Assert.That(built.Hooks.SelectMany(h => h.Attachments), Is.Empty);
        }

        [Test]
        public void AStepThatRanAgainIsListedOnceForEachRunWithItsOwnOutput()
        {
            // As Reqnroll writes a retried block: every run names the same test step, and the test case also lists an entry
            // for the repeated run that nothing refers to.
            var built = Build(["t0", "t0", "t1", "hook"], repeated: true, ("t0#1", "first"), ("t0#2", "second"));

            Assert.That(built.Steps.Select(s => s.Text), Is.EqualTo(new[] { "a", "a", "b" }));
            Assert.That(built.Steps.Select(s => s.Attachments.Select(a => a.Body).SingleOrDefault()),
                Is.EqualTo(new[] { "first", "second", null }));
        }

        [Test]
        public void AStepAddedByAnotherAttemptIsNotListedWhereItDidNotRun()
        {
            // The test case comes from the first attempt, which ran an added step; this one did not need it.
            var built = Build(["t0", "t1", "hook"], repeated: false, added: true);

            Assert.That(built.Steps.Select(s => s.Text), Is.EqualTo(new[] { "a", "b" }));
        }

        [Test]
        public void EarlierAttemptsOfARetriedBlockAreFoldedBeforeTheFinalOne()
        {
            var built = Build(["t0", "t1", "t0", "t1", "hook"], repeated: false,
                ("t0#1", Failure("block", 1)),
                ("t1#1", ReportMarkers.WrapRetrySkipped("skipped")),
                ("hook", ReportMarkers.WrapAt(2, ReportMarkers.WrapBlockRestart(1, 2, "again"))));

            Assert.That(built.Steps.Select(s => (s.Text, s.Status)), Is.EqualTo(new[]
            {
                ("a", ReportStatus.PassedWithWarnings), ("b", ReportStatus.Passed)
            }));
            Assert.That(built.Steps.Select(s => s.Retried), Is.EqualTo(new[] { true, false }));
            var earlier = built.Steps[0].EarlierAttempts.Single();
            Assert.That(earlier.AttemptNumber, Is.EqualTo(1));
            Assert.That(earlier.Steps.Select(s => (s.Text, s.Status)), Is.EqualTo(new[]
            {
                ("a", ReportStatus.Failed), ("b", ReportStatus.Skipped)
            }));
            Assert.That((earlier.Steps[0].ErrorMessage, earlier.Steps[0].StackTrace), Is.EqualTo(("Boom: 1", "at 1")));
            Assert.That(built.Status, Is.EqualTo(ReportStatus.Passed));
            Assert.That(built.Steps.Concat(earlier.Steps).SelectMany(s => s.Attachments.Concat(s.OutputAfter)), Is.Empty);
            Assert.That(built.Hooks.SelectMany(h => h.Attachments), Is.Empty);
        }

        [Test]
        public void EveryFailedAttemptOfABlockIsKeptAndTheStepsAroundItStay()
        {
            var built = Build(["t0", "t1", "t1", "t1", "hook"], repeated: false,
                ("t1#1", Failure("block", 1)),
                ("t1#2", Failure("block", 2)),
                ("hook", ReportMarkers.WrapAt(2, ReportMarkers.WrapBlockRestart(1, 1, "again"))),
                ("hook", ReportMarkers.WrapAt(3, ReportMarkers.WrapBlockRestart(2, 1, "again"))));

            Assert.That(built.Steps.Select(s => s.Text), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(built.Steps[1].EarlierAttempts.Select(a => a.AttemptNumber), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void AStepThatPassedAfterFailedTriesPassedWithWarnings()
        {
            var built = Build(("t0", Failure("step", 1)), ("t0", Failure("step", 2)));

            Assert.That(built.Steps[0].Status, Is.EqualTo(ReportStatus.PassedWithWarnings));
            Assert.That(built.Steps[0].RetryFailures.Select(f => (f.Attempt, f.Error, f.StackTrace)),
                Is.EqualTo(new[] { (1, "Boom: 1", "at 1"), (2, "Boom: 2", "at 2") }));
            Assert.That(built.Steps[0].Attachments, Is.Empty);
        }

        [Test]
        public void TheLineThatSumsUpARetryIsNotShownAsOutput()
        {
            var built = Build(("t0", Failure("step", 1)), ("t0", ReportMarkers.WrapRetryOutcome("succeeded on attempt 2")),
                ("hook", ReportMarkers.WrapAt(2, ReportMarkers.WrapRetryOutcome("Block succeeded on attempt 2"))));

            Assert.That(built.Steps[0].RetryFailures, Has.Count.EqualTo(1));
            Assert.That(built.Steps.SelectMany(s => s.Attachments.Concat(s.OutputAfter)), Is.Empty);
        }

        [Test]
        public void WhatEachTryOfAStepWroteStaysWithThatTry()
        {
            var built = Build(
                ("t0", "first try"), ("t0", Failure("step", 1)),
                ("t0", "second try"), ("t0", Failure("step", 2)),
                ("t0", "third try"));

            Assert.That(built.Steps[0].RetryFailures.Select(f => f.Attachments.Single().Body),
                Is.EqualTo(new[] { "first try", "second try" }));
            Assert.That(built.Steps[0].Attachments.Select(a => a.Body), Is.EqualTo(new[] { "third try" }));
            Assert.That(built.Steps.Select(s => s.Retried), Is.EqualTo(new[] { true, false }));
        }

        private static string Failure(string scope, int attempt)
            => ReportMarkers.WrapRetryFailure(scope, attempt, $"Boom: {attempt}", $"at {attempt}", "failed");

        /// <summary>A scenario of two steps and an after hook; each output belongs to the test step it is given with.</summary>
        private static ReportAttempt Build(params (string TestStepId, string Body)[] outputs)
            => Build(["t0", "t1", "hook"], repeated: false, outputs);

        /// <summary>An output given for "t0#2" belongs to the second run of test step t0.</summary>
        private static ReportAttempt Build(string[] run, bool repeated, params (string TestStepId, string Body)[] outputs)
            => Build(run, repeated, false, outputs);

        private static ReportAttempt Build(string[] run, bool repeated, bool added, params (string TestStepId, string Body)[] outputs)
        {
            var zero = new Timestamp(0, 0);
            var steps = new[] { "a", "b" }.Select((text, i) =>
                new Step(new Location(i + 2, null), "Given ", StepKeywordType.CONTEXT, text, null, null, $"ast{i}")).ToList();
            var scenario = new Scenario(new Location(1, null), [], "Scenario", "s", "", steps, [], "sc");
            var feature = new Feature(new Location(1, null), [], "en", "Feature", "f", "", [new FeatureChild(null, null, scenario)]);
            var pickleSteps = steps.Select((s, i) =>
                new PickleStep(null, [s.Id], $"p{i}", PickleStepType.CONTEXT, s.Text)).ToList();
            var testSteps = pickleSteps.Select((p, i) => new TestStep(null, $"t{i}", p.Id, [], [])).ToList();
            testSteps.Add(new TestStep("h", "hook", null, null, null));
            if (added) testSteps.Add(new TestStep(null, "added", "", ["definition"], []));
            if (repeated) testSteps.Insert(1, new TestStep(null, "unreferenced", "p0", [], []));

            var envelopes = new List<Envelope>
            {
                Envelope.Create(new Hook("h", null, new SourceReference(null, null, null, null), null, HookType.AFTER_TEST_CASE)),
                Envelope.Create(new GherkinDocument("f.feature", feature, [])),
                Envelope.Create(new Pickle("pickle", "f.feature", "s", "en", pickleSteps, [], ["sc"])),
                Envelope.Create(new TestCase("case", "pickle", testSteps, "run")),
                Envelope.Create(new TestCaseStarted(0, "started", "case", null, zero))
            };
            var runs = new Dictionary<string, int>();
            foreach (var id in run)
            {
                var number = runs[id] = runs.GetValueOrDefault(id) + 1;
                envelopes.Add(Envelope.Create(new TestStepStarted("started", id, zero)));
                envelopes.AddRange(outputs.Where(o => o.TestStepId == id || o.TestStepId == $"{id}#{number}").Select(o => Envelope.Create(
                    new Attachment(o.Body, AttachmentContentEncoding.IDENTITY, null, "text/x.cucumber.log+plain", null,
                        "started", id, null, null, null, zero))));
                envelopes.Add(Envelope.Create(new TestStepFinished("started", id,
                    new TestStepResult(new Duration(0, 0), null, TestStepResultStatus.PASSED, null), zero)));
            }
            envelopes.Add(Envelope.Create(new TestCaseFinished("started", zero, willBeRetried: false)));

            return AllScenarios(EnvelopeModelBuilder.Build(envelopes).Root).Single().FinalAttempt!;
        }

        private static IEnumerable<ReportScenario> AllScenarios(ReportFolder folder)
            => folder.Features.SelectMany(f => f.Scenarios).Concat(folder.Subfolders.SelectMany(AllScenarios));
    }
}
