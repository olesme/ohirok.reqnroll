# Parallel steps (prototype)

Not packed, not published, not part of the solution or CI. It answers whether `#parallel` steps can run concurrently
inside a scenario.

```gherkin
#parallel
Then the basket is paid for
#parallel
Then an email is sent to the customer
Then the order is closed
```

Adjacent `#parallel` steps are a group. Their bindings are started without waiting; the group is awaited before the next
step without the marker, or after the last step. If a step of the group failed and the scenario is still passing, a step
*the parallel steps are completed* runs and fails with their names, lines, durations and errors. Every result is written
to the output. While a binding really runs, `ParallelStepContext.Current` holds the snapshot taken when it was queued.

Run: `dotnet build src/Parallel` and then `dotnet test tests/ParallelTests/ParallelNUnitTests` (N scenarios fail on purpose).

## Verified (Reqnroll 3.3.4, NUnit)

- A binding can be invoked later from a chain link: three 600 ms steps take about 610 ms.
- It needs a second link on `IBindingDelegateInvoker`, registered in the **global** container: Reqnroll runs every binding
  in the scenario's `ExecutionContextHolder`, which concurrent steps would share. Each deferred call gets its own copy.
- The generated join works, and results are not lost when a step fails while the group is running (scenario N3).
- The generator cannot see binding attributes, so the group boundaries come from the `#parallel` hashtag.

## Open problem

A join step injected **in the middle** of a scenario breaks the Cucumber messages mapping: Reqnroll records it under the
next step of the feature (N1: *the next step runs* is reported FAILED, though it never ran) and the real step as an extra
skipped one. At the end of a scenario it is recorded as an additional step, as the soft flush is.

Options: report parallel failures only at the end of the scenario (later steps still run), or keep failing at the group
boundary and fix the messages file afterwards.

## Not covered

Custom hooks around the real invocation, the Ohirok report (real status on the step itself), a messages post-processing
script, Background steps, `#retry` / `#softassert` on parallel steps, other runners, and thread safety of step classes,
`ScenarioContext` and step output.
