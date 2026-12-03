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
invoker waits for them, writes every result to the output and keeps the failures; the scenario goes on. After the last
step, one generated call waits for the rest and, when a parallel step failed and the scenario is still passing, runs a
step *the parallel steps are completed* that fails with their names, lines, durations and errors. While a binding really
runs, `ParallelStepContext.Current` holds the snapshot taken when it was queued.

Run: `dotnet build src/Parallel` and then `dotnet test tests/ParallelTests/ParallelNUnitTests` (N scenarios fail on purpose).

## Verified (Reqnroll 3.3.4, NUnit)

- A binding can be invoked later from a chain link: three 600 ms steps take about 610 ms.
- It needs a second link on `IBindingDelegateInvoker`, registered in the **global** container: Reqnroll runs every binding
  in the scenario's `ExecutionContextHolder`, which concurrent steps would share. Each deferred call gets its own copy.
- Cucumber messages keep every step under its own name; the failure is on the step added at the end, as with the soft
  flush. Parallel steps themselves are reported passed.
- Results are not lost when a step fails while others are running (scenario N3).
- The attribute needs nothing from the generator, which cannot see bindings; the hashtag is marked by generated code.

A join step injected between steps was tried and dropped: Cucumber messages recorded it under the next step of the
feature, which then showed as failed without having run. Because of that a failed group does not stop the steps after it.

## Not covered

Custom hooks around the real invocation, the Ohirok report (real status on the step itself), a messages post-processing
script, Background steps, `#retry` / `#softassert` on parallel steps, other runners, and thread safety of step classes,
`ScenarioContext` and step output.
