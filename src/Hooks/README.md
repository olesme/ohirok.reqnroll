# Ohirok.Hooks.ReqnrollPlugin

Runs every `[AfterScenario]` hook, even when one of them fails, and fails the test with all their errors.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md) — a plugin-authoring SDK and a set of Reqnroll plugins.

## Why

Reqnroll stops at the first failing hook of a kind: when one `[AfterScenario]` hook throws, the ones after it do not run
([by design](https://docs.reqnroll.net/latest/automation/hooks.html#throwing-exceptions-from-hooks), see
[reqnroll#1117](https://github.com/reqnroll/Reqnroll/issues/1117)). That suits "before" hooks, where later ones may
depend on earlier ones, but not cleanup: one broken delete leaves the browser open, the test data in the database and
the temporary files on disk, and the next scenarios pay for it.

## Installation

```bash
dotnet add package Ohirok.Hooks.ReqnrollPlugin
```

Installing it is the switch: no code, no configuration.

## What changes

```csharp
[AfterScenario(Order = 1)] public void DeleteCustomer() => throw new InvalidOperationException("customer still referenced");
[AfterScenario(Order = 2)] public void CloseBrowser() { ... }   // runs anyway
[AfterScenario(Order = 3)] public void DeleteFiles() => throw new IOException("file in use");
```

- **Every `[AfterScenario]` hook runs**, in Reqnroll's order, whatever the hooks before it did.
- **The test fails as before, with every error.** One failing hook: its exception, exactly as without the plugin.
  Several: an `AggregateException` with each of them, `2 [AfterScenario] hooks failed: InvalidOperationException:
  customer still referenced; IOException: file in use`.
- **Each hook keeps its own result** in the test output, the Cucumber messages and the reports (the Ohirok report shows
  each failed hook with its error); the scenario's status and `TestError` are the first error's, as Reqnroll sets them.

Other hooks keep Reqnroll's behaviour: `[BeforeScenario]` and the other "before" hooks still stop at the first failure,
and `[AfterStep]`, `[AfterScenarioBlock]`, `[AfterFeature]` and `[AfterTestRun]` are not changed.

## How it works, and its one limitation

The plugin installs a subclass of Reqnroll's `TestExecutionEngine` that overrides the hook invocation Reqnroll made
overridable (`InvokeHookAsync`). Each `[AfterScenario]` hook still runs through Reqnroll's own code, which reports it;
its error is kept instead of ending the loop, and the last hook of Reqnroll's list throws the collected errors, so
Reqnroll handles the failure as it always does.

Reqnroll's hook loop is not reachable through `ITestExecutionEngine`, so this cannot be a chain link
([which services a link can wrap](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md#which-reqnroll-services-a-link-can-wrap)):
the plugin replaces the engine. Another plugin that replaces `ITestExecutionEngine` too excludes it, or is excluded,
depending on load order. None of the Ohirok plugins does.

## Related

- [PersistentCleanup](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PersistentCleanup/README.md): cleanup that
  does not depend on hooks at all, and survives crashed and interrupted runs.
- [Reporting](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md): failed hooks, inside and
  outside scenarios, in the report.
