using Io.Cucumber.Messages.Types;
using Ohirok.PluginChains.Common.Reporting;
using Ohirok.Reporting.Config;
using Ohirok.Reporting.Model;

namespace Ohirok.Reporting.Parsing
{
    /// <summary>
    /// Builds a <see cref="ReportRun"/> tree from a buffered run of Cucumber Message envelopes. One linear
    /// batch pass (called from the formatter's Dispose, not incrementally): a whole run is needed anyway to
    /// group retry attempts and reruns, so the envelopes are buffered rather than streamed.
    /// </summary>
    public static class EnvelopeModelBuilder
    {
        public static ReportRun Build(IReadOnlyList<Envelope> envelopes)
        {
            var gherkinDocsByUri = new Dictionary<string, GherkinDocument>();
            var picklesById = new Dictionary<string, Pickle>();
            var testCasesById = new Dictionary<string, TestCase>();
            var testCaseStartedById = new Dictionary<string, TestCaseStarted>();
            var testCaseFinishedByStartedId = new Dictionary<string, TestCaseFinished>();

            var attachmentsByStartedId = new Dictionary<string, List<Attachment>>();
            var hooksById = new Dictionary<string, Hook>();
            var stepDefinitionsById = new Dictionary<string, StepDefinition>();

            // Reqnroll reuses the first TestStep.Id for every later run of the same thing in one attempt: each firing of a
            // BeforeStep/AfterStep hook, and each run of a step that a retried block runs again. A run is therefore what
            // came between one TestStepStarted and its TestStepFinished; the runs of one id are taken in the order they ran.
            var openRunByKey = new Dictionary<string, StepRun>();
            var runsByKey = new Dictionary<string, Queue<StepRun>>();
            // The test steps each attempt (TestCaseStarted) started, in order, one entry per run.
            var startedTestStepIdsByStartedId = new Dictionary<string, List<string>>();

            // Cucumber Messages have no feature hooks, so Reqnroll reports [BeforeFeature]/[AfterFeature] as test-run hooks
            // (TestRunHookStarted/Finished, HookType BEFORE/AFTER_TEST_RUN). A feature's documents are emitted when the
            // feature starts, right before its BeforeFeature hooks run; how many documents preceded a hook execution tells
            // a feature hook from a BeforeTestRun hook (which runs before any feature) and which feature it belongs to.
            var gherkinUrisInOrder = new List<string>();
            var runHookStartsById = new Dictionary<string, RunHookStart>();
            var runHookFinished = new List<TestRunHookFinished>();
            var envelopeIndex = -1;
            var lastFeatureActivityIndex = -1; // the last feature document or test case start

            Timestamp? testRunStartedTimestamp = null;
            Timestamp? testRunFinishedTimestamp = null;

            foreach (var env in envelopes)
            {
                envelopeIndex++;
                if (env.GherkinDocument != null)
                {
                    gherkinDocsByUri[env.GherkinDocument.Uri ?? ""] = env.GherkinDocument;
                    gherkinUrisInOrder.Add(env.GherkinDocument.Uri ?? "");
                    lastFeatureActivityIndex = envelopeIndex;
                }
                else if (env.TestRunHookStarted != null)
                    runHookStartsById[env.TestRunHookStarted.Id] = new RunHookStart(env.TestRunHookStarted, gherkinUrisInOrder.Count, envelopeIndex);
                else if (env.TestRunHookFinished != null)
                    runHookFinished.Add(env.TestRunHookFinished);
                else if (env.Pickle != null)
                    picklesById[env.Pickle.Id] = env.Pickle;
                else if (env.TestCase != null)
                    testCasesById[env.TestCase.Id] = env.TestCase;
                else if (env.TestCaseStarted != null)
                {
                    testCaseStartedById[env.TestCaseStarted.Id] = env.TestCaseStarted;
                    lastFeatureActivityIndex = envelopeIndex;
                }
                else if (env.TestCaseFinished != null)
                    testCaseFinishedByStartedId[env.TestCaseFinished.TestCaseStartedId] = env.TestCaseFinished;
                else if (env.TestStepStarted != null)
                {
                    var startedKey = StepKey(env.TestStepStarted.TestCaseStartedId, env.TestStepStarted.TestStepId);
                    if (!runsByKey.TryGetValue(startedKey, out var runs))
                        runsByKey[startedKey] = runs = new Queue<StepRun>();
                    runs.Enqueue(openRunByKey[startedKey] = new StepRun());
                    if (!startedTestStepIdsByStartedId.TryGetValue(env.TestStepStarted.TestCaseStartedId, out var ranSequence))
                        startedTestStepIdsByStartedId[env.TestStepStarted.TestCaseStartedId] = ranSequence = [];
                    ranSequence.Add(env.TestStepStarted.TestStepId);
                }
                else if (env.TestStepFinished != null)
                {
                    var key = StepKey(env.TestStepFinished.TestCaseStartedId, env.TestStepFinished.TestStepId);
                    if (openRunByKey.TryGetValue(key, out var finishedRun))
                    {
                        finishedRun.Finished = env.TestStepFinished;
                        openRunByKey.Remove(key);
                    }
                }
                else if (env.Attachment?.TestCaseStartedId != null)
                {
                    if (!attachmentsByStartedId.TryGetValue(env.Attachment.TestCaseStartedId, out var list))
                        attachmentsByStartedId[env.Attachment.TestCaseStartedId] = list = [];
                    list.Add(env.Attachment);

                    if (env.Attachment.TestStepId != null)
                    {
                        var stepKey = StepKey(env.Attachment.TestCaseStartedId, env.Attachment.TestStepId);
                        if (openRunByKey.TryGetValue(stepKey, out var openRun))
                            openRun.Attachments.Add(env.Attachment);
                    }
                }
                else if (env.Hook != null)
                    hooksById[env.Hook.Id] = env.Hook;
                else if (env.StepDefinition != null)
                    stepDefinitionsById[env.StepDefinition.Id] = env.StepDefinition;
                else if (env.TestRunStarted != null)
                    testRunStartedTimestamp = env.TestRunStarted.Timestamp;
                else if (env.TestRunFinished != null)
                    testRunFinishedTimestamp = env.TestRunFinished.Timestamp;
            }

            var attemptsByTestCaseId = RetryAttemptGrouper.GroupByTestCaseId(testCaseStartedById, testCaseFinishedByStartedId);
            var runHooks = ClassifyRunHooks(
                gherkinUrisInOrder, runHookStartsById, runHookFinished, lastFeatureActivityIndex, hooksById, testCasesById, picklesById);
            var failedBeforeFeatureHooksByUri = runHooks.ByFeatureUri.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Where(h => h.Type == "BeforeFeature" && h.Status == ReportStatus.Failed).ToList());

            var backgroundByStepId = new Dictionary<string, string>();
            var stepsById = new Dictionary<string, Step>();
            var scenarioByAstId = new Dictionary<string, ReportScenario>();
            var root = new ReportFolder { Name = "" };
            var issuesByStartedId = new Dictionary<string, List<ReportIssueSummary>>();
            var hashtagsByStepId = new Dictionary<string, string[]>();
            // Steps that report their result later: the step each id names, and the results, per attempt.
            var deferredByStartedId = new Dictionary<string, List<(IssueMarkerParser.StepMarker Marker, ReportStep? Owner)>>();
            var commentsByAnchorId = new Dictionary<string, string>();
            // Output that belongs elsewhere than where its envelope is: after a step, or on the step a result is for.
            var movedByStartedId = new Dictionary<string, List<(int? StepsBefore, string? StepRef, ReportAttachment Output)>>();

            StepRun? NextRun(string testCaseStartedId, string testStepId)
                => runsByKey.TryGetValue(StepKey(testCaseStartedId, testStepId), out var runs) && runs.Count > 0
                    ? runs.Dequeue()
                    : null;

            var restartsByStartedId = new Dictionary<string, List<BlockRestart>>();

            // A try that a retry took back reached Reqnroll as passed; the step gets what really happened to it.
            void ApplyRetry(IssueMarkerParser.RetryMarker retry, ReportStep? step, int? stepsBefore, string testCaseStartedId)
            {
                if (retry.Kind == "restart" && stepsBefore != null)
                {
                    if (!restartsByStartedId.TryGetValue(testCaseStartedId, out var restarts))
                        restartsByStartedId[testCaseStartedId] = restarts = [];
                    restarts.Add(new BlockRestart(retry.Attempt, retry.Steps, stepsBefore.Value));
                }
                else if (step == null || retry.Kind is not ("failed" or "skipped"))
                    return;
                else if (retry.Kind == "skipped")
                    step.Status = ReportStatus.Skipped;
                else if (retry.Scope == "block")
                {
                    step.Status = ReportStatus.Failed;
                    step.ErrorMessage = retry.Error;
                    step.StackTrace = retry.Details;
                }
                else
                {
                    step.Retried = true;
                    step.RetryFailures.Add(new ReportRetryFailure { Attempt = retry.Attempt, Error = retry.Error, StackTrace = retry.Details });
                    if (step.Status == ReportStatus.Passed)
                        step.Status = ReportStatus.PassedWithWarnings;
                }
            }

            List<ReportAttachment> BuildAttachments(IEnumerable<Attachment> atts, string testCaseStartedId, ReportStep? owner = null)
            {
                var list = new List<ReportAttachment>();
                foreach (var a in atts)
                {
                    if (a.ContentEncoding != AttachmentContentEncoding.BASE64 && a.MediaType == "text/x.cucumber.log+plain" && a.Body != null)
                    {
                        int? stepsBefore = ReportMarkers.TryUnwrapAt(a.Body, out var position, out var body) ? position : null;
                        var scan = new IssueMarkerParser.ScanResult();
                        var cleaned = IssueMarkerParser.Scan(body, scan);

                        if (scan.Issues.Count > 0)
                        {
                            if (!issuesByStartedId.TryGetValue(testCaseStartedId, out var bucket))
                                issuesByStartedId[testCaseStartedId] = bucket = [];
                            bucket.AddRange(scan.Issues);
                        }

                        if (scan.Steps.Count > 0)
                        {
                            if (!deferredByStartedId.TryGetValue(testCaseStartedId, out var deferred))
                                deferredByStartedId[testCaseStartedId] = deferred = [];
                            deferred.AddRange(scan.Steps.Select(m => (m, owner)));
                        }

                        foreach (var retry in scan.Retries)
                        {
                            ApplyRetry(retry, owner, stepsBefore, testCaseStartedId);
                            // A step's own retry runs inside the step: what came before this belongs to the try that failed.
                            if (owner != null && retry.Kind == "failed" && retry.Scope == "step")
                            {
                                owner.RetryFailures[owner.RetryFailures.Count - 1].Attachments.AddRange(list);
                                list.Clear();
                            }
                        }

                        if (cleaned == null) continue;

                        var output = new ReportAttachment
                        {
                            MediaType = a.MediaType,
                            Body = cleaned,
                            IsBase64Encoded = false,
                            FileName = a.FileName,
                            Url = a.Url
                        };
                        var resultFor = owner == null ? scan.Steps.FirstOrDefault(m => m.Status != null)?.Ref : null;
                        if (stepsBefore == null && resultFor == null)
                        {
                            list.Add(output);
                            continue;
                        }

                        if (!movedByStartedId.TryGetValue(testCaseStartedId, out var moved))
                            movedByStartedId[testCaseStartedId] = moved = [];
                        moved.Add((stepsBefore, resultFor, output));
                        continue;
                    }

                    list.Add(ToReportAttachment(a));
                }
                return list;
            }

            void RegisterSteps(IEnumerable<Step> steps, string? background = null)
            {
                foreach (var step in steps)
                {
                    stepsById[step.Id] = step;
                    if (background != null)
                        backgroundByStepId[step.Id] = background;
                }
            }

            string? BackgroundOf(Step? step) => step != null && backgroundByStepId.TryGetValue(step.Id, out var b) ? b : null;

            List<string> Tags(IEnumerable<Tag> tags) => tags?.Select(t => t.Name).ToList() ?? [];

            // The pickle's steps (Background included), as they would have run, each Skipped.
            List<ReportStep> NotRunSteps(Pickle pickle) => [.. (pickle.Steps ?? [])
                .Select(ps =>
                {
                    var astStep = ps.AstNodeIds?.Select(id => stepsById.TryGetValue(id, out var s) ? s : null).FirstOrDefault(s => s != null);
                    return new ReportStep
                    {
                        Keyword = astStep?.Keyword?.Trim() ?? "",
                        Text = ps.Text ?? "",
                        Hashtags = astStep != null && hashtagsByStepId.TryGetValue(astStep.Id, out var h) ? [.. h] : [],
                        Comment = astStep != null && commentsByAnchorId.TryGetValue(astStep.Id, out var c) ? c : null,
                        Argument = ToArgument(astStep),
                        Background = BackgroundOf(astStep),
                        Status = ReportStatus.Skipped
                    };
                })];

            List<ReportStep> StaticSteps(IEnumerable<Step> steps) => [.. steps
                .Select(s => new ReportStep
                {
                    Keyword = s.Keyword?.Trim() ?? "",
                    Text = s.Text ?? "",
                    Hashtags = hashtagsByStepId.TryGetValue(s.Id, out var h) ? [.. h] : [],
                    Comment = commentsByAnchorId.TryGetValue(s.Id, out var c) ? c : null,
                    Argument = ToArgument(s)
                })];

            void AddScenarioOrOutline(Scenario scenario, List<ReportScenario> scenarios, List<ReportScenarioOutline> outlines, string keyPrefix)
            {
                RegisterSteps(scenario.Steps);

                if (scenario.Examples == null || scenario.Examples.Count == 0)
                {
                    var rs = new ReportScenario
                    {
                        Name = scenario.Name,
                        ScenarioKey = keyPrefix + "::" + scenario.Name,
                        Description = scenario.Description,
                        Tags = Tags(scenario.Tags),
                        Comment = commentsByAnchorId.TryGetValue(scenario.Id, out var scenarioComment) ? scenarioComment : null,
                        Attempts = { new ReportAttempt { Steps = StaticSteps(scenario.Steps) } }
                    };
                    scenarios.Add(rs);
                    scenarioByAstId[scenario.Id] = rs;
                    return;
                }

                var outline = new ReportScenarioOutline
                {
                    Name = scenario.Name,
                    Description = scenario.Description,
                    Tags = Tags(scenario.Tags),
                    Comment = commentsByAnchorId.TryGetValue(scenario.Id, out var outlineComment) ? outlineComment : null,
                    StepTemplates = StaticSteps(scenario.Steps)
                };

                foreach (var examples in scenario.Examples)
                {
                    var headers = examples.TableHeader?.Cells?.Select(c => c.Value ?? "").ToList() ?? [];
                    var exampleSet = new ReportExampleSet
                    {
                        Name = examples.Name,
                        Description = examples.Description,
                        Tags = Tags(examples.Tags),
                        Comment = commentsByAnchorId.TryGetValue(examples.Id, out var exampleSetComment) ? exampleSetComment : null,
                        Headers = headers
                    };

                    var rowIndex = 0;
                    foreach (var row in examples.TableBody ?? [])
                    {
                        var cells = row.Cells ?? [];
                        var argumentValues = new Dictionary<string, string>();
                        for (var cellIndex = 0; cellIndex < cells.Count; cellIndex++)
                        {
                            var header = cellIndex < headers.Count ? headers[cellIndex] : "Column" + (cellIndex + 1);
                            argumentValues[header] = cells[cellIndex].Value ?? "";
                        }

                        var rs = new ReportScenario
                        {
                            // Fallback if no matching Pickle is ever found below - overwritten with the instantiated
                            // text once the pickle-processing pass resolves rs.Name = pickle.Name.
                            Name = scenario.Name,
                            NameTemplate = scenario.Name,
                            ScenarioKey = keyPrefix + "::" + scenario.Name + "::" + examples.Name + "::" + rowIndex,
                            Comment = commentsByAnchorId.TryGetValue(row.Id, out var rowComment) ? rowComment : null,
                            ArgumentValues = argumentValues
                        };
                        exampleSet.Scenarios.Add(rs);
                        scenarioByAstId[row.Id] = rs;
                        rowIndex++;
                    }

                    outline.ExampleSets.Add(exampleSet);
                }

                outlines.Add(outline);
            }

            void AddFeatureToFolderTree(string uri, ReportFeature feature)
            {
                var normalized = (uri ?? "").Replace('\\', '/');
                // "." and ".." (feature files linked from outside the project) name no folder.
                var segments = normalized.Split('/').Where(s => s is not ("" or "." or "..")).ToArray();
                var dirs = segments.Length > 0 ? segments.Take(segments.Length - 1) : [];

                var current = root;
                foreach (var dir in dirs)
                {
                    var next = current.Subfolders.FirstOrDefault(f => f.Name == dir);
                    if (next == null)
                    {
                        next = new ReportFolder { Name = dir };
                        current.Subfolders.Add(next);
                    }
                    current = next;
                }

                current.Features.Add(feature);
            }

            foreach (var kvp in gherkinDocsByUri)
            {
                var uri = kvp.Key;
                var doc = kvp.Value;
                var feature = doc.Feature;
                if (feature == null) continue;

                foreach (var kv in StaticHashtagAssociator.Associate(doc))
                    hashtagsByStepId[kv.Key] = kv.Value;

                // Read from this document's own comment dict (not the shared commentsByAnchorId below) for the
                // Feature-level lookup specifically - FeatureAnchorId is the one sentinel key shared by every
                // document (Feature has no wire-format Id), so merging it into the cross-document dict and reading
                // it back out would leak one feature file's Feature-comment onto every subsequent feature file that
                // has none of its own. Every other anchor kind (Rule/Scenario/Examples/TableRow/Step) has a real,
                // globally-unique Id, so merging is safe for those.
                var docComments = StaticHashtagAssociator.AssociateComments(doc);
                foreach (var kv in docComments)
                    commentsByAnchorId[kv.Key] = kv.Value;

                var reportFeature = new ReportFeature
                {
                    Name = feature.Name,
                    Description = feature.Description,
                    Uri = uri,
                    Tags = Tags(feature.Tags),
                    Comment = docComments.TryGetValue(StaticHashtagAssociator.FeatureAnchorId, out var featureComment) ? featureComment : null
                };

                foreach (var child in feature.Children ?? [])
                {
                    if (child.Background != null)
                    {
                        RegisterSteps(child.Background.Steps, "feature");
                        reportFeature.Background = StaticSteps(child.Background.Steps);
                        reportFeature.BackgroundName = child.Background.Name;
                        reportFeature.BackgroundDescription = child.Background.Description;
                    }
                    else if (child.Scenario != null)
                        AddScenarioOrOutline(child.Scenario, reportFeature.Scenarios, reportFeature.ScenarioOutlines, uri);
                    else if (child.Rule != null)
                    {
                        var reportRule = new ReportRule
                        {
                            Name = child.Rule.Name,
                            Description = child.Rule.Description,
                            Tags = Tags(child.Rule.Tags),
                            Comment = commentsByAnchorId.TryGetValue(child.Rule.Id, out var ruleComment) ? ruleComment : null
                        };

                        foreach (var ruleChild in child.Rule.Children ?? [])
                        {
                            if (ruleChild.Background != null)
                            {
                                RegisterSteps(ruleChild.Background.Steps, "rule");
                                reportRule.Background = StaticSteps(ruleChild.Background.Steps);
                                reportRule.BackgroundName = ruleChild.Background.Name;
                                reportRule.BackgroundDescription = ruleChild.Background.Description;
                            }
                            else if (ruleChild.Scenario != null)
                                AddScenarioOrOutline(ruleChild.Scenario, reportRule.Scenarios, reportRule.ScenarioOutlines, uri + "::" + child.Rule.Name);
                        }

                        reportFeature.Rules.Add(reportRule);
                    }
                }

                if (runHooks.ByFeatureUri.TryGetValue(uri, out var featureHookExecutions))
                    reportFeature.Hooks = featureHookExecutions;

                AddFeatureToFolderTree(uri, reportFeature);
            }

            foreach (var pickle in picklesById.Values)
            {
                var rs = pickle.AstNodeIds?.Select(id => scenarioByAstId.TryGetValue(id, out var s) ? s : null).FirstOrDefault(s => s != null);
                if (rs == null) continue;

                // Outline example rows are constructed with the raw un-instantiated Scenario Outline title
                // (kept on NameTemplate); the Pickle carries the actual substituted text, which is what the
                // tree should display - plain (non-outline) scenarios have no placeholders, so this is a no-op there.
                if (pickle.Name != null) rs.Name = pickle.Name;
                rs.Tags = pickle.Tags?.Select(t => t.Name).ToList() ?? rs.Tags;

                var testCase = testCasesById.Values.FirstOrDefault(tc => tc.PickleId == pickle.Id);
                if (testCase == null)
                {
                    // The feature's BeforeFeature hook failed: the runner fails each of its tests with the hook's error,
                    // so the scenario is shown failed by that hook, its steps not run. An @ignore'd scenario is not run
                    // by the runner at all and stays Not run.
                    if (failedBeforeFeatureHooksByUri.TryGetValue(pickle.Uri ?? "", out var featureHooks)
                        && featureHooks.Count > 0
                        && !(pickle.Tags ?? []).Any(t => string.Equals(t.Name, "@ignore", StringComparison.OrdinalIgnoreCase)))
                    {
                        var notRunSteps = NotRunSteps(pickle);
                        var featureHookCopies = featureHooks.Select(CopyHook).ToList();
                        rs.Attempts = [new ReportAttempt
                        {
                            AttemptNumber = 1,
                            Status = DeriveAttemptStatus(notRunSteps, featureHookCopies),
                            Steps = notRunSteps,
                            Hooks = featureHookCopies
                        }];
                        rs.Issues = [];
                        rs.Status = DeriveScenarioStatus(rs.FinalAttempt, 1, rs.Issues);
                        rs.FilterMatches = ReportFilterMatcher.Match(rs, ReportingConfig.Filters);
                    }
                    continue;
                }

                if (!attemptsByTestCaseId.TryGetValue(testCase.Id, out var attemptPairs) || attemptPairs.Count == 0) continue;

                var realStepTestStepIds = new HashSet<string>(
                    (testCase.TestSteps ?? [])
                        .Where(ts => ts.PickleStepId != null)
                        .Select(ts => ts.Id));
                var hookTestStepIds = new HashSet<string>(
                    (testCase.TestSteps ?? [])
                        .Where(ts => ts.HookId != null)
                        .Select(ts => ts.Id));
                var pickleStepsById = (pickle.Steps ?? []).ToDictionary(ps => ps.Id);
                var testStepsById = (testCase.TestSteps ?? []).GroupBy(ts => ts.Id).ToDictionary(g => g.Key, g => g.First());

                var attempts = new List<ReportAttempt>();
                var scenarioIssues = new List<ReportIssueSummary>();

                foreach (var pair in attemptPairs)
                {
                    var started = pair.Started;

                    // One ordered pass over what this attempt ran: its TestStepStarted sequence, in execution order, so
                    // a BeforeStep hook is seen right before the step it wraps and an AfterStep hook right after it,
                    // and those hooks attach to that ReportStep (old SpecFlow LivingDoc precedent: step/hook output nests
                    // inside the step). Not TestCase.TestSteps: Reqnroll builds the test case from the first attempt
                    // and reports every firing of a step hook with the id of its first occurrence, so after a retry the
                    // test case lacks the hooks of steps the first attempt skipped, and it lists hook slots that never
                    // run. Steps of the test case that this attempt never started keep their place after what ran.
                    var ranTestStepIds = startedTestStepIdsByStartedId.TryGetValue(started.Id, out var ranIds) ? ranIds : [];
                    var ranTestStepIdSet = new HashSet<string>(ranTestStepIds);
                    var ran = ranTestStepIds
                        .Select(id => testStepsById.TryGetValue(id, out var ts) ? ts : null)
                        .OfType<TestStep>()
                        .ToList();
                    // Of what this attempt did not run, only the feature's own steps are listed: an added step is there only
                    // when it ran. For a step that ran again, Reqnroll also lists a test step that no run refers to.
                    var ranPickleStepIds = new HashSet<string>(ran.Select(ts => ts.PickleStepId).OfType<string>()); // "" for an added step
                    var attemptTestSteps = ran
                        .Concat((testCase.TestSteps ?? []).Where(ts => ts.HookId == null && !ranTestStepIdSet.Contains(ts.Id)
                            && !string.IsNullOrEmpty(ts.PickleStepId) && !ranPickleStepIds.Contains(ts.PickleStepId)))
                        .ToList();

                    var steps = new List<ReportStep>();
                    var hooks = new List<ReportHook>();
                    var pendingBeforeStepHooks = new List<ReportHook>();

                    foreach (var testStep in attemptTestSteps)
                    {
                        if (testStep.HookId != null)
                        {
                            var hook = hooksById.TryGetValue(testStep.HookId, out var h) ? h : null;
                            var hookType = FormatHookType(hook?.Type);

                            var reportHook = new ReportHook
                            {
                                Type = hookType,
                                SourceReference = FormatSourceReference(hook?.SourceReference)
                            };

                            if (NextRun(started.Id, testStep.Id) is { Finished: { } hookFinished } hookRun)
                            {
                                reportHook.Status = MapStatus(hookFinished.TestStepResult.Status);
                                reportHook.ErrorMessage = hookFinished.TestStepResult.Message;
                                reportHook.StackTrace = hookFinished.TestStepResult.Exception?.StackTrace;
                                reportHook.DurationMs = ToMilliseconds(hookFinished.TestStepResult.Duration);
                                reportHook.Attachments = BuildAttachments(hookRun.Attachments, started.Id);
                            }

                            if (hookType == "BeforeStep")
                                pendingBeforeStepHooks.Add(reportHook);
                            else if (hookType == "AfterStep" && steps.Count > 0)
                                steps[steps.Count - 1].AfterHooks.Add(reportHook);
                            else
                                hooks.Add(reportHook);

                            continue;
                        }

                        // A step a plugin's generator added (bound to a step definition, but to no Gherkin step - e.g.
                        // Catchy's end-of-scenario soft-assertion flush) is a real step of the scenario: it can fail it.
                        var pickleStep = !string.IsNullOrEmpty(testStep.PickleStepId) && pickleStepsById.TryGetValue(testStep.PickleStepId, out var ps) ? ps : null;
                        var isGenerated = pickleStep == null && (testStep.StepDefinitionIds?.Count ?? 0) > 0;
                        if (pickleStep == null && !isGenerated)
                            continue;

                        var astStepId = pickleStep?.AstNodeIds?.FirstOrDefault(id => stepsById.ContainsKey(id));
                        var astStep = astStepId != null ? stepsById[astStepId] : null;

                        var stepDefinitionId = testStep.StepDefinitionIds?.FirstOrDefault();
                        var pattern = stepDefinitionId != null && stepDefinitionsById.TryGetValue(stepDefinitionId, out var stepDefinition)
                            ? stepDefinition.Pattern?.Source
                            : null;

                        var reportStep = new ReportStep
                        {
                            // "*" is Gherkin's keyword for a step without a Given/When/Then role.
                            Keyword = isGenerated ? "*" : astStep?.Keyword?.Trim() ?? "",
                            Text = isGenerated ? pattern ?? "" : pickleStep!.Text ?? "",
                            Hashtags = astStep != null && hashtagsByStepId.TryGetValue(astStep.Id, out var stepHashtags)
                                ? [.. stepHashtags]
                                : [],
                            Comment = astStep != null && commentsByAnchorId.TryGetValue(astStep.Id, out var stepComment)
                                ? stepComment
                                : null,
                            Argument = ToArgument(astStep),
                            Background = BackgroundOf(astStep),
                            Pattern = pattern
                        };

                        var stepRun = NextRun(started.Id, testStep.Id);
                        if (stepRun?.Finished is { } finished)
                        {
                            reportStep.Status = MapStatus(finished.TestStepResult.Status);
                            reportStep.DurationMs = ToMilliseconds(finished.TestStepResult.Duration);
                            reportStep.ErrorMessage = finished.TestStepResult.Message;
                            reportStep.StackTrace = finished.TestStepResult.Exception?.StackTrace;
                        }

                        if (stepRun != null)
                            reportStep.Attachments = BuildAttachments(stepRun.Attachments, started.Id, reportStep);

                        if (pendingBeforeStepHooks.Count > 0)
                        {
                            reportStep.BeforeHooks = pendingBeforeStepHooks;
                            pendingBeforeStepHooks = [];
                        }

                        steps.Add(reportStep);
                    }

                    // Attachments not tied to a real Gherkin step or a hook - i.e. purely scenario-scoped
                    // (TestStepId == null, such as SoftAssert's flush-time signal fired from a plain AfterScenario
                    // event handler rather than a hook) - are rolled up at the attempt level so their ReportIssue
                    // markers are still scanned and counted. Hook-attributed attachments are surfaced on their
                    // own ReportHook.Attachments above instead of being merged in here.
                    var attemptAttachments = attachmentsByStartedId.TryGetValue(started.Id, out var scenarioAttachments)
                        ? BuildAttachments(scenarioAttachments.Where(a => a.TestStepId == null || (!realStepTestStepIds.Contains(a.TestStepId) && !hookTestStepIds.Contains(a.TestStepId))), started.Id)
                        : [];

                    if (issuesByStartedId.TryGetValue(started.Id, out var attemptIssues))
                        scenarioIssues.AddRange(attemptIssues);

                    var stepsByRef = deferredByStartedId.TryGetValue(started.Id, out var deferredSteps)
                        ? ApplyDeferredResults(deferredSteps)
                        : [];

                    var outputBeforeSteps = new List<ReportAttachment>();
                    if (movedByStartedId.TryGetValue(started.Id, out var movedOutput))
                    {
                        foreach (var (stepsBefore, stepRef, output) in movedOutput)
                        {
                            if (stepRef != null && stepsByRef.TryGetValue(stepRef, out var resultStep))
                                resultStep.Attachments.Add(output);
                            else if (stepsBefore == 0)
                                outputBeforeSteps.Add(output);
                            else if (stepsBefore != null && steps.Count > 0)
                                steps[Math.Min(stepsBefore.Value, steps.Count) - 1].OutputAfter.Add(output);
                            else
                                attemptAttachments.Add(output);
                        }
                    }

                    // After the output is placed: positions count every step that ran.
                    if (restartsByStartedId.TryGetValue(started.Id, out var blockRestarts))
                        FoldBlockAttempts(steps, blockRestarts);

                    attempts.Add(new ReportAttempt
                    {
                        AttemptNumber = (int)started.Attempt + 1,
                        WillBeRetried = pair.Finished?.WillBeRetried ?? false,
                        Status = DeriveAttemptStatus(steps, hooks),
                        OutputBeforeSteps = outputBeforeSteps,
                        Steps = steps,
                        Attachments = attemptAttachments,
                        Hooks = hooks
                    });
                }

                rs.Attempts = attempts;
                rs.Issues = scenarioIssues;
                rs.Status = DeriveScenarioStatus(rs.FinalAttempt, attempts.Count, scenarioIssues);
                rs.Hashtags = [.. scenarioIssues.SelectMany(i => i.Hashtags).Distinct()];
                rs.FilterMatches = ReportFilterMatcher.Match(rs, ReportingConfig.Filters);
            }

            var startedAt = ToDateTimeOffset(testRunStartedTimestamp);
            var finishedAt = ToDateTimeOffset(testRunFinishedTimestamp);
            return new ReportRun
            {
                Root = root,
                Hooks = runHooks.TestRun,
                FilterGroups = ReportingConfig.Filters,
                StartedAt = startedAt,
                FinishedAt = finishedAt,
                DurationMs = startedAt != null && finishedAt != null ? (finishedAt.Value - startedAt.Value).TotalMilliseconds : (double?)null
            };
        }

        private static Dictionary<string, ReportStep> ApplyDeferredResults(List<(IssueMarkerParser.StepMarker Marker, ReportStep? Owner)> markers)
        {
            var stepsByRef = markers.Where(m => m.Marker.Status == null && m.Owner != null)
                .GroupBy(m => m.Marker.Ref).ToDictionary(g => g.Key, g => g.First().Owner!);
            foreach (var step in stepsByRef.Values)
                step.RanInParallel = true;

            foreach (var (marker, _) in markers)
            {
                if (marker.Status == null || !stepsByRef.TryGetValue(marker.Ref, out var step)) continue;
                if (marker.DurationMs is { } duration) step.DurationMs = duration;
                if (marker.Status == "failed")
                {
                    step.Status = ReportStatus.Failed;
                    step.ErrorMessage = marker.Error;
                }
            }

            return stepsByRef;
        }

        private sealed class BlockRestart(int attempt, int steps, int stepsBefore)
        {
            public int Attempt { get; } = attempt;
            public int Steps { get; } = steps;
            public int StepsBefore { get; } = stepsBefore;
        }

        /// <summary>Moves the failed attempts of a retried block from the list of steps to the first step of its last one.</summary>
        private static void FoldBlockAttempts(List<ReportStep> steps, List<BlockRestart> restarts)
        {
            // Later blocks first, so that the positions of the earlier ones hold.
            for (var last = restarts.Count - 1; last >= 0;)
            {
                var first = last;
                while (first > 0 && restarts[first - 1].Attempt == restarts[first].Attempt - 1
                                 && restarts[first - 1].StepsBefore == restarts[first].StepsBefore - restarts[first].Steps)
                    first--;

                var size = restarts[first].Steps;
                var start = restarts[first].StepsBefore - size;
                var finalStart = restarts[last].StepsBefore;
                if (size > 0 && start >= 0 && finalStart < steps.Count)
                {
                    var attempts = restarts.GetRange(first, last - first + 1)
                        .Select(r => new ReportBlockAttempt { AttemptNumber = r.Attempt, Steps = steps.GetRange(r.StepsBefore - r.Steps, r.Steps) })
                        .ToList();

                    for (var i = 0; i < size && finalStart + i < steps.Count; i++)
                    {
                        var step = steps[finalStart + i];
                        if (!attempts.Any(a => a.Steps[i].Status == ReportStatus.Failed)) continue;
                        step.Retried = true;
                        if (step.Status == ReportStatus.Passed)
                            step.Status = ReportStatus.PassedWithWarnings;
                    }

                    steps[finalStart].EarlierAttempts = attempts;
                    steps.RemoveRange(start, finalStart - start);
                }

                last = first - 1;
            }
        }

        private sealed class StepRun
        {
            public TestStepFinished? Finished { get; set; }
            public List<Attachment> Attachments { get; } = [];
        }

        private static string StepKey(string testCaseStartedId, string testStepId) => testCaseStartedId + "|" + testStepId;

        /// <summary>Where a TestRunHookStarted came in the stream: after how many feature documents, at which envelope.</summary>
        private sealed class RunHookStart(TestRunHookStarted started, int documentsBefore, int index)
        {
            public TestRunHookStarted Started { get; } = started;
            public int DocumentsBefore { get; } = documentsBefore;
            public int Index { get; } = index;
        }

        private sealed class RunHookExecutions
        {
            public List<ReportHook> TestRun { get; } = [];
            public Dictionary<string, List<ReportHook>> ByFeatureUri { get; } = [];
        }

        /// <summary>
        /// Sorts the test-run hook executions into test-run hooks and feature hooks; Reqnroll reports both as
        /// BEFORE/AFTER_TEST_RUN. A feature's documents are emitted when it starts, right before its BeforeFeature hooks,
        /// and its AfterFeature hooks run after its last test.
        /// <list type="bullet">
        /// <item>A Before hook that started before any feature's documents is a BeforeTestRun hook; one that started after
        /// is a BeforeFeature hook of the nearest preceding feature, or, when it failed, of the nearest preceding feature
        /// without test cases (a feature whose BeforeFeature hook fails runs none of its scenarios).</item>
        /// <item>An After hook is an AfterFeature hook (of the nearest preceding feature) when it has a tag expression, ran
        /// more than once, or was followed by more features or tests: a test-run hook takes no tags and runs once, at the
        /// end. Otherwise it is an AfterTestRun hook, except in a run of a single feature, where an untagged AfterFeature
        /// hook looks the same: "AfterFeature or AfterTestRun".</item>
        /// </list>
        /// Several features running in parallel can interleave their messages; the attribution then follows the order.
        /// </summary>
        private static RunHookExecutions ClassifyRunHooks(
            List<string> gherkinUrisInOrder,
            Dictionary<string, RunHookStart> runHookStartsById,
            List<TestRunHookFinished> runHookFinished,
            int lastFeatureActivityIndex,
            Dictionary<string, Hook> hooksById,
            Dictionary<string, TestCase> testCasesById,
            Dictionary<string, Pickle> picklesById)
        {
            var result = new RunHookExecutions();
            if (runHookFinished.Count == 0) return result;

            var urisWithTestCases = new HashSet<string>(testCasesById.Values
                .Select(tc => picklesById.TryGetValue(tc.PickleId, out var p) ? p.Uri ?? "" : null)
                .OfType<string>());
            var executions = runHookFinished
                .Select(f => (Finished: f, Start: runHookStartsById.TryGetValue(f.TestRunHookStartedId, out var s) ? s : null))
                .Where(e => e.Start != null)
                .ToList();
            var executionCountByHookId = executions.GroupBy(e => e.Start!.Started.HookId).ToDictionary(g => g.Key, g => g.Count());
            var featureCount = gherkinUrisInOrder.Distinct().Count();

            foreach (var (finished, start) in executions)
            {
                if (!hooksById.TryGetValue(start!.Started.HookId, out var hook)) continue;

                var preceding = gherkinUrisInOrder.Take(start.DocumentsBefore).ToList();
                var failed = finished.Result?.Status == TestStepResultStatus.FAILED;
                string type;
                string? featureUri = null;

                if (hook.Type == HookType.BEFORE_TEST_RUN)
                {
                    if (preceding.Count == 0)
                        type = "BeforeTestRun";
                    else
                    {
                        type = "BeforeFeature";
                        featureUri = (failed ? preceding.LastOrDefault(u => !urisWithTestCases.Contains(u)) : null) ?? preceding[preceding.Count - 1];
                    }
                }
                else if (hook.Type == HookType.AFTER_TEST_RUN)
                {
                    var isFeatureHook = !string.IsNullOrEmpty(hook.TagExpression)
                                        || executionCountByHookId[hook.Id] > 1
                                        || start.Index < lastFeatureActivityIndex;
                    if (isFeatureHook && preceding.Count > 0)
                    {
                        type = "AfterFeature";
                        featureUri = preceding[preceding.Count - 1];
                    }
                    else
                        type = preceding.Count > 0 && featureCount == 1 ? "AfterFeature or AfterTestRun" : "AfterTestRun";
                }
                else continue;

                var reportHook = new ReportHook
                {
                    Type = type,
                    SourceReference = FormatSourceReference(hook.SourceReference),
                    Status = finished.Result != null ? MapStatus(finished.Result.Status) : ReportStatus.Unknown,
                    DurationMs = ToMilliseconds(finished.Result?.Duration),
                    ErrorMessage = finished.Result?.Message,
                    StackTrace = finished.Result?.Exception?.StackTrace
                };

                if (featureUri == null)
                    result.TestRun.Add(reportHook);
                else
                {
                    if (!result.ByFeatureUri.TryGetValue(featureUri, out var list))
                        result.ByFeatureUri[featureUri] = list = [];
                    list.Add(reportHook);
                }
            }

            return result;
        }

        private static ReportHook CopyHook(ReportHook h) => new()
        {
            Type = h.Type,
            SourceReference = h.SourceReference,
            Status = h.Status,
            DurationMs = h.DurationMs,
            ErrorMessage = h.ErrorMessage,
            StackTrace = h.StackTrace,
            Attachments = [.. h.Attachments]
        };

        /// <summary>DocString/DataTable are static Gherkin syntax carried on the AST <see cref="Step"/> - never
        /// runtime-computed, so this reads straight off the already-parsed document rather than any execution data.</summary>
        private static ReportStepArgument? ToArgument(Step? astStep)
        {
            if (astStep?.DocString != null)
            {
                return new ReportStepArgument
                {
                    Kind = "docstring",
                    MediaType = astStep.DocString.MediaType,
                    Text = astStep.DocString.Content
                };
            }

            if (astStep?.DataTable != null)
            {
                return new ReportStepArgument
                {
                    Kind = "datatable",
                    Rows = [.. (astStep.DataTable.Rows ?? []).Select(row => (row.Cells ?? []).Select(c => c.Value ?? "").ToList())]
                };
            }

            return null;
        }

        private static string FormatHookType(HookType? type)
        {
            return type switch
            {
                HookType.BEFORE_TEST_RUN => "BeforeTestRun",
                HookType.AFTER_TEST_RUN => "AfterTestRun",
                HookType.BEFORE_TEST_CASE => "BeforeScenario",
                HookType.AFTER_TEST_CASE => "AfterScenario",
                HookType.BEFORE_TEST_STEP => "BeforeStep",
                HookType.AFTER_TEST_STEP => "AfterStep",
                _ => "Hook",
            };
        }

        private static string? FormatSourceReference(SourceReference? sourceRef)
        {
            // Reqnroll identifies hook methods by class and method name (JavaMethod), not by file.
            if (sourceRef?.Uri == null)
            {
                var method = sourceRef?.JavaMethod;
                if (method == null || string.IsNullOrEmpty(method.MethodName)) return null;
                var className = method.ClassName ?? "";
                var shortClassName = className.Substring(className.LastIndexOf('.') + 1);
                return shortClassName.Length > 0 ? shortClassName + "." + method.MethodName : method.MethodName;
            }
            return sourceRef.Location != null ? $"{sourceRef.Uri}:{sourceRef.Location.Line}" : sourceRef.Uri;
        }

        private static double ToMilliseconds(Duration? duration) =>
            duration == null ? 0 : duration.Seconds * 1000.0 + duration.Nanos / 1_000_000.0;

        private static DateTimeOffset? ToDateTimeOffset(Timestamp? timestamp) =>
            timestamp == null ? (DateTimeOffset?)null : DateTimeOffset.FromUnixTimeSeconds(timestamp.Seconds).AddTicks(timestamp.Nanos / 100);

        private static ReportAttachment ToReportAttachment(Attachment a) => new()
        {
            MediaType = a.MediaType,
            Body = a.Body,
            IsBase64Encoded = a.ContentEncoding == AttachmentContentEncoding.BASE64,
            FileName = a.FileName,
            Url = a.Url
        };

        private static ReportStatus MapStatus(TestStepResultStatus status)
        {
            return status switch
            {
                TestStepResultStatus.PASSED => ReportStatus.Passed,
                TestStepResultStatus.SKIPPED => ReportStatus.Skipped,
                TestStepResultStatus.PENDING => ReportStatus.Pending,
                TestStepResultStatus.UNDEFINED => ReportStatus.Undefined,
                TestStepResultStatus.AMBIGUOUS => ReportStatus.Ambiguous,
                TestStepResultStatus.FAILED => ReportStatus.Failed,
                _ => ReportStatus.Unknown,
            };
        }

        private static readonly ReportStatus[] TrueFailureStatusesWorstFirst =
        [
            ReportStatus.Failed, ReportStatus.Ambiguous, ReportStatus.Undefined, ReportStatus.Pending
        ];

        /// <summary>
        /// A single attempt's own literal wire status - true failure statuses win outright; a scenario where
        /// every step is Skipped/Unknown (never actually ran) reports as a real Skipped/Unknown; otherwise Passed.
        /// A failed hook fails the attempt like a failed step does: a broken cleanup, a failing Before hook (which
        /// leaves every step skipped) or a soft-assertion flush in an After hook must never look green.
        /// Never PassedWithWarnings - that escalation is a scenario-level concept, applied by <see cref="DeriveScenarioStatus"/>.
        /// </summary>
        private static ReportStatus DeriveAttemptStatus(List<ReportStep> steps, List<ReportHook> hooks)
        {
            var hookFailed = hooks.Concat(steps.SelectMany(s => s.BeforeHooks.Concat(s.AfterHooks)))
                .Any(h => h.Status == ReportStatus.Failed);
            if (hookFailed) return ReportStatus.Failed;

            var statuses = new HashSet<ReportStatus>(steps.Select(s => s.Status));

            foreach (var failureStatus in TrueFailureStatusesWorstFirst)
                if (statuses.Contains(failureStatus)) return failureStatus;

            if (steps.Count == 0 || steps.All(s => s.Status == ReportStatus.Skipped || s.Status == ReportStatus.Unknown))
                return statuses.Contains(ReportStatus.Skipped) ? ReportStatus.Skipped : ReportStatus.Unknown;

            return ReportStatus.Passed;
        }

        /// <summary>
        /// Scenario-level status is never a flat "worst step wins" (that would report a scenario as Skipped just
        /// because one #ignore'd step among otherwise-passing steps sets its own status to Skipped). The final attempt's true-failure/Skipped/Unknown status always passes straight
        /// through unchanged - a final attempt that Passed escalates to PassedWithWarnings when it was retried, has an
        /// associated <see cref="ReportIssueSummary"/>, or still has some Skipped steps of its own.
        /// </summary>
        internal static ReportStatus DeriveScenarioStatus(ReportAttempt? finalAttempt, int attemptCount, List<ReportIssueSummary> issues)
        {
            if (finalAttempt == null) return ReportStatus.NotRun;
            // A scenario-level @xfail that passed fails the test after its last step; the report must say failed too.
            if (issues.Any(i => i.Category == ReportIssueCategory.XFailPassed))
                return ReportStatus.Failed;
            // A failure the scenario's @xfail / @afail tag expected: the test passed, so the report must not say failed.
            if (finalAttempt.Status != ReportStatus.Passed && issues.Any(i => i.Category == ReportIssueCategory.ExpectedFailure))
                return ReportStatus.PassedWithWarnings;
            if (finalAttempt.Status != ReportStatus.Passed) return finalAttempt.Status;

            var hasIssue = attemptCount > 1 || issues.Count > 0 || finalAttempt.Steps.Any(s => s.Status == ReportStatus.Skipped);
            return hasIssue ? ReportStatus.PassedWithWarnings : ReportStatus.Passed;
        }
    }
}
