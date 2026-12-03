# Ohirok.HookFailure.ReqnrollPlugin

Decides what happens when a cleanup hook fails: by default every `[AfterScenario]`, `[AfterFeature]` and
`[AfterTestRun]` hook still runs after a failing one, and the test fails with all their errors. Settings, a decision
hook and attributes on your hooks can stop the remaining hooks instead, or report a failure without failing the test.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md); built on the [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md) as a binding-invoker chain link, so it works together with the other plugins built on it.

## Installation

```bash
dotnet add package Ohirok.HookFailure.ReqnrollPlugin
```

No code needed. Installing it changes one thing: a failing cleanup hook no longer keeps the hooks after it from running.

## Reqnroll stops at the first failing hook, on purpose

When a hook throws, Reqnroll runs no further hook of that kind
([hooks documentation](https://docs.reqnroll.net/latest/automation/hooks.html#throwing-exceptions-from-hooks)). Its
maintainers keep it that way ([reqnroll#1117](https://github.com/reqnroll/Reqnroll/issues/1117)): stopping at the first
error avoids making things worse, the same way the steps after a failed step are skipped, and it matches the other
Cucumber implementations. For "before" hooks that is clearly right, since a later hook usually relies on an earlier one.

For cleanup it often is not: one broken delete leaves the browser open, the test data in the database and the temporary
files on disk, and the next scenarios pay for it. Before installing this plugin, consider whether one of these fits
better, since they keep Reqnroll's behaviour:

- **Cleanup that does not depend on hooks.**
  [PersistentCleanup](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PersistentCleanup/README.md) records each
  cleanup as it is created, performs them at the end of the scenario one by one, and performs the leftovers of a failed,
  crashed or interrupted run at the start of the next one.
- **Disposable objects in the scenario container.** An `IDisposable` that Reqnroll's container created for a scenario
  (a browser session, a database transaction taken by a step definition's constructor) is disposed when the scenario's
  context is cleaned up, which Reqnroll does after the `[AfterScenario]` hooks whether they failed or not.
- **One hook with `try`/`finally`** for cleanup steps that belong together and must run in order.

Use this plugin when your cleanup is spread over independent hooks (several plugins, several teams, several resources)
and each of them must run.

## What changes

```csharp
[AfterScenario(Order = 1)] public void DeleteCustomer() => throw new InvalidOperationException("customer still referenced");
[AfterScenario(Order = 2)] public void CloseBrowser() { ... }   // still runs
[AfterScenario(Order = 3)] public void DeleteFiles() => throw new IOException("file in use");
```

- **Every hook runs**, in Reqnroll's order, whatever the hooks before it did.
- **The test fails with every error**, once all the hooks have run: an `AggregateException` naming each failed hook,
  `2 [AfterScenario] hooks failed: Hooks.DeleteCustomer: InvalidOperationException: customer still referenced;
  Hooks.DeleteFiles: IOException: file in use`. Reqnroll then handles it as any hook failure: the scenario's status and
  `TestError`, the test runner's result.
- **Each failure is written where it happened**: `-> error: [AfterScenario] Hooks.DeleteCustomer failed: ...` in that
  hook's output, and a `HookFailed` issue for the report.
- **The SDK's output flush always runs.** It is the last `[AfterScenario]` hook (the SDK registers it with the highest
  order) and writes what other Ohirok plugins deferred to the end of the scenario; without this plugin a failing hook
  skips it too.

## Configuration

```json
{
  "hookFailure": {
    "afterScenario": { "afterFailure": "continue", "result": "fail" },
    "afterFeature":  { "afterFailure": "continue", "result": "fail" },
    "afterTestRun":  { "afterFailure": "continue", "result": "fail" }
  }
}
```

| Key | Default | Meaning |
| --- | --- | --- |
| `afterFailure` | `continue` | `continue`: the hooks after a failing one still run. `stop`: they do not, as in Reqnroll, except those marked `[RunDespiteFailures]`. |
| `result` | `fail` | `fail`: the failures fail the test, as in Reqnroll. `report`: they do not; they are written to the output and reported as issues (see [In reports](#in-reports)). |
| `bindingInvokerOrder` | `4000` | Position in the binding-invoker chain; the highest order is closest to the hook, so this link sees the hook's own exception first (see the [SDK README](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md)). |

`[AfterFeature]` and `[AfterTestRun]` hooks run after the tests, so their failure never turns a passed test red: the
test runner reports it as a teardown error, with or without this plugin. For them `report` only means that nothing is
thrown at the end.

Other hook types (`[AfterStep]`, `[AfterScenarioBlock]` and every "before" hook) keep Reqnroll's behaviour. If you need
one of them covered, please open an issue.

## Deciding per failure

A decision hook runs when a hook fails, before the hooks after it, and can override the settings for that failure. The
last decision wins:

```csharp
using Ohirok.HookFailure;

[Binding]
public class HookFailureDecisions
{
    // The database is gone: the remaining cleanup would only fail too.
    [OnHookFailure("ex:SqlException")]
    public void StopWhenTheDatabaseIsDown(HookFailureContext failure) => failure.Stop();

    // A known flaky cleanup must not turn the build red.
    [OnHookFailure("method:Hooks.DeleteTempFiles")]
    public void ReportFlakyCleanup(HookFailureContext failure) => failure.Report();
}
```

`HookFailureContext` holds the failed hook (`Hook`, `HookType`), the `Exception`, and the `ScenarioContext` and
`FeatureContext` when there are; `Stop()` / `Continue()` decide about the remaining hooks, `Fail()` / `Report()` about
the test. Filters work as for every SDK hook (`!` excludes, `*` and `?` match): tags (`@db`), the exception's type
(`ex:SqlException`), the hook type (`hook:AfterScenario`) and the hook method (`method:Hooks.DeleteCustomer`).

## Marking your hooks

```csharp
[AfterScenario, RunDespiteFailures]          // must always run, even after a decision to stop
public void CloseBrowser() { ... }

[AfterScenario(Order = 2), SkipAfterFailure] // depends on the earlier hooks: runs only if they passed
public void DeleteOrders() { ... }
```

A hook that is not run writes `-> skipped: an earlier [AfterScenario] hook failed` to its output.

## In reports

| Outcome | Test runner | Cucumber messages, Reqnroll's HTML report, other formatters | [Ohirok report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md) |
| --- | --- | --- | --- |
| Hooks failed, `result: fail` (default) | failed, with the `AggregateException` | failed; the failure is on the last hook (usually the SDK's output flush) and names every failed hook; the earlier failed hooks are passed steps with their error in their output | failed; each failed hook as a `HookFailed` issue |
| Hooks failed, `result: report` | passed | passed; the errors only in the hooks' output | *passed with warnings* (`HookFailed`) |
| A hook skipped after a failure | as above | a passed hook step, `-> skipped: ...` in its output | as above |

*Passed with warnings* is a status of the Ohirok report and of tools built on the SDK's report signals. Other reporters know
only Reqnroll's statuses, so with `result: report` they show the scenario as plainly passed. The earlier failed hooks
look passed in them for a technical reason: Reqnroll records a hook as failed only when its exception reaches
Reqnroll, and keeping it from Reqnroll is what lets the next hook run.

## How it works

Reqnroll runs the hooks of one kind in a loop that ends at the first exception reaching it, and every hook passes
through the binding-invoker chain. The plugin's link catches a cleanup hook's exception there, so Reqnroll calls the
next hook; decides for each hook whether to call it at all; and on the last hook of Reqnroll's list (the same list
Reqnroll builds: the hooks whose scope matches, one per method, by order) throws the failures that fail the test.
Reqnroll records every hook's start and end itself, called or not, so a test case keeps the same hook steps on every
attempt. Nothing of Reqnroll is replaced.

## See also

- [PersistentCleanup](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PersistentCleanup/README.md): cleanup that
  survives failed, crashed and interrupted runs.
- [Reporting](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md): hooks inside and outside
  scenarios, and the issues of every Ohirok plugin.
