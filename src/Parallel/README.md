# Parallel steps (prototype)

Not packed, not published, not part of the solution or CI. It answers whether steps can run concurrently inside a
scenario. A step is parallel when its binding has `[ParallelStep]` or the step has the `#parallel` hashtag.

```gherkin
#parallel
Then the basket is paid for
#parallel
Then an email is sent to the customer
Then the order is closed
```

Parallel step definitions are started without waiting. Before the next step definition that is not parallel, the binding
invoker waits for them; the scenario goes on. After the last step, one generated call waits for the rest and, when a
parallel step failed and the scenario is still passing, runs a step *the parallel steps are completed* that fails with
their names, lines, durations and errors.

To stop on failures earlier:

- `#flushparallel` above a step: the same report runs **before** that step, and only when something failed;
- the step `Then the parallel steps are completed`;
- from step code, inject `ParallelSteps` and call `FlushAsync()`.

`[BeforeParallelStep]` and `[AfterParallelStep]` hooks run around the real invocation (Reqnroll's step hooks run when the
step is queued). They take `ParallelStepContext` and filter by tags and, after the step, by exception. Hooks of parallel
steps run one at a time. `ParallelStepContext.Current` holds the snapshot while a binding or hook runs.

The Ohirok report shows each parallel step's real status, error and duration on the step itself.
Run: `dotnet build src/Parallel` and then `dotnet test tests/ParallelTests/ParallelNUnitTests` (N scenarios fail on purpose).

## Verified (Reqnroll 3.3.4, NUnit)

- A binding can be invoked later from a chain link: three 600 ms steps take about 610 ms.
- It needs a second link on `IBindingDelegateInvoker`, registered in the **global** container: Reqnroll runs every binding
  in the scenario's `ExecutionContextHolder`, which concurrent steps would share. Each deferred call gets its own copy.
- Reqnroll maps executed steps to feature steps with a counter (`ScenarioInfo.PickleStepSequence`, internal). A step
  added between them is run with the counter taken away, so Cucumber messages record it as an added step.
- Reqnroll keeps no output written between steps: results are written from an `[AfterScenario]` hook, which also covers a
  scenario that already failed. The Ohirok report applies them through `<ohirok-step>` markers
  (`ReportMarkers.WrapStep`, SDK).
- Other formatters report parallel steps as passed; the failure is on the added step.

## Not covered

A messages post-processing script, Background steps, `#retry` / `#softassert` on parallel steps, other runners, and thread
safety of step classes, `ScenarioContext` and step output.
