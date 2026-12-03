# Ohirok.Parallel.ReqnrollPlugin

Runs marked steps of a Reqnroll scenario concurrently and reports their failures together.

**Experimental.** The plugin sets an internal Reqnroll property (`ScenarioInfo.PickleStepSequence`) around the step it
adds. Verified with Reqnroll 3.3.4 on NUnit, MSTest, xUnit v3 and TUnit.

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
status, error and duration.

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

## With other plugins

- **SoftAssert:** `#softassert` works on a parallel step; failures are reported by SoftAssert's flush.
- **XFail and Ignore:** `#xfail`, `#afail` and `#ignore` work on parallel steps.
- **Retry:** scenario, step and block retries work. Each parallel step retries on its own, with its own
  `GetRetryContext()`; a retried block waits for its parallel steps and repeats all of them. When a retried scenario passes,
  an added report step of an earlier attempt can show as *unknown*.

The default orders settle the combinations: a failure is retried before SoftAssert captures it, and an expected failure is
not retried.
