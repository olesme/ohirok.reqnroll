# Ohirok.Parallel.ReqnrollPlugin

Runs marked steps of a Reqnroll scenario concurrently and reports their failures together. It also limits how many
scenarios run at once: [one at a time, a few at a time, in groups, or alone](#scenario-parallelism).

```shell
dotnet add package Ohirok.Parallel.ReqnrollPlugin
```

## Usage

Mark each step that may run concurrently, with the `#parallel` hashtag in the feature file or `[ParallelStep]` on the
binding:

```gherkin
#parallel
Then the basket is paid for
#parallel
Then an email is sent to the customer
Then the order is closed
```

```csharp
[Then("the audit entry is written"), ParallelStep]
public async Task AuditAsync() => await _audit.WaitForEntryAsync();
```

`#parallelblock` marks a group at once, from the step under it to the end of its Given/When/Then block (And and But
continue it). Put `#endparallel` where the group has to end earlier; the step under that comment is not part of it.

```gherkin
# The three sources do not depend on each other, load them at once #parallelblock
Given the customer is loaded
And the catalogue is loaded
And the prices are loaded
When the customer places an order
```

The plugin waits for one block before it starts the next.

### Comments that document themselves

A hashtag sits in an ordinary Gherkin comment, so say in the same comment what runs together and why:

```gherkin
# Neither notification waits for the other #parallelblock
Then an email is sent to the customer
And a message is posted to the warehouse
# Both are out; the order may be closed now #endparallel
And the order is closed
```

Put the hashtag last, with a space before it and no punctuation after it: `#parallel.` is a different hashtag.

A parallel step is started and not awaited. Before the next step that is not parallel, the plugin waits for all of them,
so there is no queue to manage. Asynchronous and synchronous step methods both run concurrently; a synchronous one holds a
thread-pool thread while it blocks.

## Failures

A failed parallel step does not stop the scenario. After the last step, the scenario fails with a step *the parallel steps
are completed* that lists every failed step with its line, duration and error. If another step fails first, the scenario
stops with that error, and the parallel results are still written to the output.

To stop on failures earlier:

| | |
| --- | --- |
| `#flushparallel` in a comment | reports at that place in the scenario, only when something failed |
| `Then the parallel steps are completed` | an explicit step |
| `ParallelSteps.FlushAsync()` | from step code; inject `ParallelSteps` |

## Hooks

Reqnroll's `[BeforeStep]` and `[AfterStep]` run when the step is queued. `[BeforeParallelStep]` and `[AfterParallelStep]`
run around the real call, take `ParallelStepContext`, and filter by tags and, after the step, by exception. Hooks of
parallel steps run one at a time. `ParallelStepContext.Current` describes the running step (text, line, queue time).

```csharp
[AfterParallelStep("@api")]
public void Log(ParallelStepContext step) => Console.WriteLine($"{step.Text}: {step.Duration}");
```

## Reports

The [Ohirok report](https://www.nuget.org/packages/Ohirok.Reporting.ReqnrollPlugin) shows each parallel step's own
status, error and duration, and marks it as parallel.

Other formatters record a parallel step as passed when it is queued; the failure is on the added step. To give the steps
their real results in the Cucumber messages file, run the script from the package's `tools` folder before your reporter:

```shell
pwsh Apply-ParallelResults.ps1 messages.ndjson messages.parallel.ndjson
```

## Rules for parallel steps

- **Shared state is yours to protect.** Concurrent steps share the step class instance, injected objects and
  `ScenarioContext`, none of which is thread-safe. Resolve what you need in the constructor, not inside the step.
- **Do not depend on order** between steps of one group.
- Read the step's own text from `ParallelStepContext.Current`; `ScenarioStepContext` has moved on to a later step.
- A parallel step cannot return a value to a nested step or call `ParallelSteps.FlushAsync()`.
- Output and attachments of a parallel step are written after the scenario's last step, with its result.
  `GetRetryContext()`; a retried block waits for its parallel steps and repeats all of them. When a retried scenario passes,
  an added report step of an earlier attempt can show as *unknown*.

The default orders settle the combinations: a failure is retried before SoftAssert captures it, and an expected failure is
not retried.

## Scenario parallelism

Whether tests run in parallel at all is a setting of the test runner. The tags below limit it for the scenarios you mark,
and everything else keeps running as the runner is set up. The plugin does not switch parallel execution on.

### Tags

| Tag | Meaning |
| --- | --- |
| `@sequential` | The tests of this scenario (its Examples rows, or its `@repeat` runs) go one at a time. Other scenarios are not held back. The same as `@parallel:max:1`. |
| `@parallel:max:3` | At most three tests of this scenario at a time. |
| `@parallel:group:db` | The scenario belongs to the group `db`; the group's limit is in the configuration. All scenarios of a group share it, in every feature. |
| `@exclusive` | No other test runs at the same time. The same as `@parallel:none`. |

`@sequential` and `@exclusive` differ in what they keep away: `@sequential` only the other runs of the same scenario,
`@exclusive` every other test. A scenario without Examples is a single test, so `@sequential` and `@parallel:max:K` on it
change nothing.

A tag goes on a scenario, a `Rule` or the `Feature`. The most specific level wins; two parallelism tags on one level, an
unknown group, or `@parallel` without a value fail the build with the file and line. These are Gherkin tags and have
nothing to do with the `#parallel` hashtags of steps above.

### Groups, rules and the default limit

```json
{
  "parallel": {
    "mode": "runner",
    "groups": { "db": 1, "ui": 3 },
    "rules": { "ui": [ "^ui$", "^browser:" ] },
    "defaultMax": 0
  }
}
```

| Key | Default | Meaning |
| --- | --- | --- |
| `mode` | `runner` | How the tags are carried out: `runner` or `gate`, see below. |
| `groups` | `{}` | Group name to the most scenarios of the group at a time. Names use letters, digits, `-` and `_`. |
| `rules` | `{}` | Group name to regular expressions (case ignored) matched against the tags of a scenario, its rule and its feature, without the `@`. A scenario with a matching tag and no parallelism tag of its own belongs to the group. A scenario that matches the rules of two groups fails the build. |
| `defaultMax` | `0` | The `@parallel:max:K` of every scenario that no tag and no rule covers. `0` leaves them to the runner. |
| `gateInterceptorOrder` | `-2000000` | Order of the gate among the wrappers other plugins put around the test method (a lower order is the outer wrapper). By default it is outside Retry and XFail, so a retried run keeps its place. |

A rule puts a scenario into a group, so it is carried out like the tag `@parallel:group:Name`. The default limit is carried out
like `@parallel:max:K` on each scenario it covers: it holds back the Examples rows or `@repeat` runs of that scenario, not
different scenarios from each other, and a scenario without Examples needs nothing. What each mode and provider can express
is [below](#the-two-modes); in `runner` mode the build fails where the provider cannot, as for the tag.

So `"rules": { "ui": ["^ui$"] }` limits every scenario already tagged `@ui` to the limit of the group `ui`, without a new tag in
the feature files. An explicit parallelism tag beats a rule, and a rule beats the default limit.

### The two modes

Choose one in `parallel.mode`. A tag that the chosen mode cannot carry out exactly fails the build, naming the test
provider and what to do instead; nothing is replaced by a weaker or a stronger rule.

**`runner`** puts the attributes of your unit test provider on the generated tests. The runner enforces them, and its
scheduler knows about them, so nothing waits on a worker.

| Tag | NUnit | MSTest | xUnit v3 | TUnit |
| --- | --- | --- | --- | --- |
| `@exclusive` on the `Feature` | `NonParallelizable` on the class | `DoNotParallelize` on the class | a collection with `DisableParallelization` for the feature (a type is generated) | `NotInParallel` on the class |
| `@exclusive` on a scenario or a rule | `NonParallelizable` on the method, if the scenario has no Examples | `DoNotParallelize` on the method | build error: put it on the `Feature` | `NotInParallel` on the method |
| `@sequential` on a scenario with Examples | `NonParallelizable` on the method | build error: use `@exclusive` or `gate` | build error: use `gate` | `NotInParallel` with a key of the scenario |
| `@parallel:max:K`, K above 1 | build error: use `gate` | build error: use `gate` | build error: use `gate` | `ParallelLimiter` with a type for the scenario (generated) |
| `@parallel:group:Name`, limit 1 | build error: use `gate` | build error: use `gate` | build error: use `gate` | `NotInParallel` with a key of the group |
| `@parallel:group:Name`, limit above 1 | build error: use `gate` | build error: use `gate` | build error: use `gate` | `ParallelLimiter` with a type of the group (generated) |

On NUnit, an exclusive scenario with Examples is a build error because the attribute that would keep the other tests
away from its rows works only on the class. A tag on the feature also covers the scenarios without Examples.

**`gate`** holds the generated test back at run time until a place in the gate of its scenario or group is free, and
keeps the place until the `AfterScenario` hooks have finished, so the next test never starts while the previous one is still
cleaning up. It works the same on every runner, and for any limit and any group. It cannot keep other tests away, so
`@exclusive` is a build error.

### Switching parallel execution on

The tags only hold tests back. Whether the runner runs tests at the same time is set in your test project:

| Runner | Setting |
| --- | --- |
| NUnit | `[assembly: Parallelizable(ParallelScope.All)]` and `[assembly: LevelOfParallelism(8)]` |
| MSTest | `[assembly: Parallelize(Workers = 8, Scope = ExecutionScope.MethodLevel)]` |
| xUnit v3 (4.0 or later) | `[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.All, MaxThreads = 8)]`; the default mode runs the tests of one feature one after another. Before 4.0 that is the only way: features run at once, the tests of one feature do not |
| TUnit | parallel by default |

### Limits and risks

- `runner` depends on the attributes of the runner and on how its version treats them. They were measured on NUnit 5.0.0,
  MSTest 4.5.3, xUnit v3 4.0.3 and TUnit 1.87.0 with the suites in `tests/ParallelScenarioTests`; another version may
  behave differently.
- `gate`: a test that waits for its place occupies a worker of the runner meanwhile. With low limits and a small worker
  count the waiting tests can use all workers, and tests that need no waiting then wait for a free worker. Keep the number
  of workers above the sum of the limits.
- The runner mode of an unknown test provider (a custom one) fails every parallelism tag, because its attributes are not known.
- TUnit's groups above 1 are carried by types that a source generator in the package writes from the `parallel.groups` of the
  project's `reqnroll.json`. It reads that file only, so the groups must be in it.
- To switch off individual tags or features of the plugin through the configuration, open an issue or a discussion, as for any
  other idea or problem.

### How it works

After Reqnroll has generated a test method, the plugin decides what applies to the scenario (its tag, else a rule, else the
default limit) and, in `runner` mode, adds the attributes to the method or the class. In `gate` mode it wraps the method body in
`Ohirok.Parallel.ScenarioGate.RunAsync`. TUnit's limiter types and xUnit's collection definitions are generated into the same
file, or by the source generator when they are shared by several features.
