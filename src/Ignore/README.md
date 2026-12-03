# Ohirok.Ignore

Ignoring with a reason, for whole scenarios and for single steps. `@ignore` and a commented-out step say that
something does not run, not why; here the reason goes where people look for it.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md) — a plugin-authoring SDK and a set of Reqnroll plugins.

## Installation

```bash
dotnet add package Ohirok.Ignore.ReqnrollPlugin
```

No code and no MSBuild setup needed. It brings [StepHashtags](https://github.com/olesme/ohirok.reqnroll/blob/main/src/StepHashtags/README.md),
which carries the step hashtags (`#ignore`) to the runtime.

## Configuration

```json
{
  "ignore": {
    "tags": {
      "@ignore:bug": "Known product defect",
      "@ignore:todo": "Scenario not yet implemented",
      "@wip": "Work in progress",
      "@ignore:flaky": ""
    },
    "hashtags": {
      "#ignore:bug": "Known product defect",
      "#ignore:env": "Needs the new environment"
    }
  }
}
```

Each key is a tag or a step hashtag (the `@` / `#` is optional), each value the reason. An empty reason gives the name
itself (`ignore:flaky`). A tag or hashtag that is not configured is an ordinary one: `@ignore:other` and `#ignore:other`
skip nothing.

| Key | Default | Meaning |
| --- | --- | --- |
| `ignore.tags` | `{}` | Scenario alias → reason. |
| `ignore.hashtags` | `{}` | Step hashtag alias → reason. |
| `ignore.markSkippedInReport` | `false` | Show a skipped step as *Skipped* in the report; otherwise it keeps the status the runner gave it. |
| `ignore.bindingInvokerOrder` | `1000` | Position of the step-skipping invoker in the binding-invoker chain (see the [SDK README](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md)). |
| `ignore.generationInterceptorOrder` | `600` | Position among the plugins that rewrite the feature before generation (lower first). After AutoTags (`500`), so a tag AutoTags adds can be an alias. |

## Scenarios

```gherkin
@ignore:bug
Scenario: User can export a report
    ...
```

is skipped, and the runner shows *Known product defect* as the reason:

| Runner | Generated attribute | Shown as |
| --- | --- | --- |
| NUnit | `[Ignore("Known product defect")]` | Ignored, with the message |
| MSTest | `[Ignore("Known product defect")]` | Skipped, with the message |
| xUnit | `[Fact(Skip = "Known product defect")]` (or `[Theory]`) | Skipped, with the reason |
| TUnit | `[Skip("Known product defect")]` | Skipped, with the reason |

Reqnroll's own `@ignore` does the ignoring, so an alias behaves exactly like `@ignore` on every runner, custom ones
included: before generation the scenarios it covers get `@ignore`, and Reqnroll's provider for the configured runner
marks each test ignored, visible as such before the run. The alias tag stays on the scenario, so reports (the Ohirok
report lists the scenario as *Not run* with its tags, Reqnroll's HTML report too) and tag filters show why. As with
`@ignore`, a feature whose tests are all skipped never starts, so Reqnroll writes nothing about it for reports; the test
results still list each test.

**The reason in the test results is a temporary solution.** Reqnroll's providers mark a test ignored through
`IUnitTestGeneratorProvider.SetTestMethodIgnore`, which takes no reason: each writes its own fixed text ("Ignored
scenario", "Ignored", or none). Until Reqnroll can pass a reason through it (see
[the discussion](https://github.com/orgs/reqnroll/discussions/1097)), the plugin changes the attribute that each of
Reqnroll's own providers writes, chosen by the configured runner (`nunit`, `mstest`, `mstest4`, `xunit`, `xunit3`,
`tunit`). With any other runner provider the test is still ignored, with that provider's own text.

Reqnroll also has a run-time path: its generated code skips a scenario with `@ignore` when the test runs anyway, for a
runner provider that cannot ignore a test statically, and the test then ends through
`IUnitTestRuntimeProvider.TestIgnore` with a fixed text. The plugin wraps that interface (an SDK chain link, so it does
not depend on the runner), and an aliased scenario skipped this way ends with the alias's reason too.

- An alias works on a scenario, a Scenario Outline (all its examples), a rule (all its scenarios) and a feature (all its
  scenarios). Each test gets its own attribute, so a feature-level alias skips its tests one by one, each with the reason.
- The most specific alias gives the reason: the scenario's, then its rule's, then its feature's.
- An alias next to `@ignore` still gives its reason. `@ignore` alone keeps Reqnroll's text.
- On an Examples block, use `@ignore`: aliases apply to whole scenarios.

## Steps

```gherkin
Scenario: Pay by card
    Given a basket with two items
    # The new carrier API is not connected yet: #ignore
    When the delivery date is shown
    #ignore:bug
    Then the invoice total includes VAT
    Then the payment is confirmed
```

A step with `#ignore`, or with a configured hashtag alias, is not executed, and the scenario goes on with the next step.
The skipped step is traced as skipped, a `StepSkipped` event is published, `-> skipped: <reason>` is written to the step
output (`#ignore`, or the alias's reason) and a `StepSkipped` issue goes to the report. The comment next to the hashtag
explains it to the reader. A test runner cannot skip a single step, so the test itself passes (the Ohirok report shows it
as *passed with warnings*).

### Your own skip logic

Any logic can skip a step from a `[BeforeStep]` hook, with a reason:

```gherkin
Scenario: Export
    # Needs a desktop session, so #local-only
    When I open the debugger visualization
```

```csharp
using Ohirok.Ignore;
using Ohirok.StepHashtags.ReqnrollPlugin;

[BeforeStep]
public void SkipLocalOnlySteps(ScenarioContext sc)
{
    if (IsCi && sc.HasStepHashtag("local-only"))
        sc.ScenarioContainer.Resolve<StepIgnore>().Skip("local-only step on CI");
}
```

The step gets the same treatment as `#ignore`, with the reason you pass, which is required. `Skip` applies to the next
step that runs, only to it. `ShouldSkip(out reason)` tells whether the current step is going to be skipped and why.
Ignoring is for exceptional situations: skipped steps must stay visible and traceable, in the feature files and in
logging and reporting, so always give a reason that tells the reader something.

### Why not just comment the step out?

The common alternative is to comment the step out. Comments in Gherkin exist to carry extra descriptions, not to hide code that doesn't work right now, and a commented-out step has several problems:

- **It is invisible to everything that is not a human reading the file.** The report shows nothing, so a skipped check looks the same as a check that never existed. An ignored step stays in the feature and in the report, with a reason.
- **Its step definition looks orphaned.** If the commented step was the only user of a definition, any "unused step definitions" script or review will point at that definition as dead code, and it can easily be deleted. The disabled step is then silently broken for good.
- **It drifts.** If a step is commented out in one place and still works in another, the definition is not orphaned, so it will be refactored. When its expression or attribute text changes, tools update the live usages and leave the commented one behind. Un-commenting it months later gives an undefined step, and nobody remembers what it was supposed to say.
- **It gets no checks.** A commented step is not matched against definitions, so typos, renamed parameters and removed bindings go unnoticed. An ignored step is still an ordinary step: it goes through binding resolution, so a definition that no longer matches shows up as an undefined step instead of rotting quietly.
- **It has no owner and no reason.** Commented-out code collects without explanation. A hashtag sits next to an ordinary comment in the same place, so the *why* (a bug id, a date, a condition) can be written as a sentence:

```gherkin
    # Flaky on the shared sandbox, #ignore until the new environment is ready.
    When I submit the payment
```

## In reports

| Outcome | Test runner | Cucumber messages, Reqnroll's HTML report, other formatters | Ohirok report |
| --- | --- | --- | --- |
| A step skipped with `#ignore` or an alias | passed | the step passed, or skipped with `markSkippedInReport`; `-> skipped: <reason>` in its output | *passed with warnings* (`StepSkipped`) |
| A scenario ignored with an alias | ignored, with the reason | not run | *Not run*, with its tags |

*Passed with warnings* is a status of the [Ohirok report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md) and of tools built on the SDK's report signals; the test runner and other reporters know only Reqnroll's statuses. All plugins side by side: [Plugin outcomes in other reporters](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md#plugin-outcomes-in-other-reporters).

## See also

- [StepHashtags](https://github.com/olesme/ohirok.reqnroll/blob/main/src/StepHashtags/README.md): step hashtags in your own hooks and step definitions.
- [AutoTags](https://github.com/olesme/ohirok.reqnroll/blob/main/src/AutoTags/README.md): tags and hashtags derived from steps, which can be aliases too.
