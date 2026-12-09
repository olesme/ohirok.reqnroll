# Ohirok.Repeat.ReqnrollPlugin

Runs a scenario N times. Tag it `@repeat:10` and you get ten tests, on NUnit, MSTest, xUnit v3 and TUnit, with Cucumber messages that match the tests one to one, so every report (Reqnroll's HTML report, the [Ohirok report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md), any formatter) shows each run as its own test.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md); built on the [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md), so it works together with the other plugins built on it.

## Installation

```sh
dotnet add package Ohirok.Repeat.ReqnrollPlugin
```

The tests are generated at build time. At test time the package only holds a run back when the tag limits how many runs are active at once (see below).

## Usage

```gherkin
@repeat:20
Scenario: The cart survives a reload
  Given a basket with two items
  When the page is reloaded
  Then the basket still has two items
```

This generates twenty tests named *The cart survives a reload (Repeat: 1 of 20)* to *(Repeat: 20 of 20)*. Every run is a test of its own: the result is the result of each, so one red run is a red test, and nothing is retried or hidden. Use it to find an unstable test or to average a timing. Use [Ohirok.Retry](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Retry/README.md) when a failure should be run again instead.

The number of the run is a column of the generated Examples, available like any Scenario Outline argument: as `<Repeat>` in step text, or in code:

```csharp
var run = (string)scenarioContext.ScenarioInfo.Arguments["Repeat"];
```

### Where it can be declared

| Tags on | Apply to |
| --- | --- |
| a scenario or Scenario Outline | that scenario |
| a `Rule` | every scenario in the rule |
| the `Feature` | every scenario in the file |

The most specific level wins: a scenario's `@repeat:` replaces its rule's, and a rule's replaces the feature's. A Scenario Outline keeps its Examples: each block is repeated N times, with the `Repeat` column added. A block that already has a `Repeat` column is left as it is.

The tag is moved to the generated Examples blocks, so every generated test carries it and a run can be selected by your test runner's category filter. An invalid tag (no positive number, an unknown mode) or two repeat tags on one level fail the build with the file and line.

### Sequential or parallel

| Tag | The runs |
| --- | --- |
| `@repeat:10` | are left to the test runner |
| `@repeat:10:sequential` | go one at a time |
| `@repeat:10:parallel:3` | go at most three at a time |
| `@repeat:10:parallel` | are left to the test runner, said explicitly |

The runs are separate tests either way, so each one is reported, filtered and rerun on its own. A limit is kept by a gate in the generated test: a run waits for a free place before it starts, and keeps the place until its `AfterScenario` hooks have finished, so the next run never starts while the previous one is still cleaning up. All runs of a scenario share one gate, including the runs of every row of an Outline. Other tests are not held back.

The gate holds runs back; it cannot make a runner run tests at once. Whether runs can overlap at all is the runner's setting: NUnit and MSTest need parallel execution switched on, TUnit runs tests in parallel by default, and xUnit runs the tests of one feature one after another (it parallelizes across feature classes only), so there a limit changes nothing. A run waiting for its place keeps a worker of the runner busy meanwhile, so a limit of 1 on a large number of runs can occupy many workers at once.

### With Variants

Install [Ohirok.Variants](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Variants/README.md) as well, and every variant is repeated: `@Browser:Chrome @Browser:Firefox @repeat:5` makes ten tests. Repeat runs after Variants by default (see the order below).

## Configuration

```json
{
  "repeat": {
    "generationInterceptorOrder": 2000,
    "gateInterceptorOrder": -2000000
  }
}
```

| Setting | Default | Meaning |
| --- | --- | --- |
| `generationInterceptorOrder` | `2000` | Order among the document hooks of other SDK plugins (ascending, each sees the previous one's result). Ohirok.Variants uses `1000`. |
| `gateInterceptorOrder` | `-2000000` | Order of the gate among the wrappers other plugins put around the test method (a lower order is the outer wrapper). By default it is outside Retry and XFail, so a retried run keeps its place. |

## How it works

The plugin rewrites the parsed feature before anything is generated: a tagged scenario becomes a Scenario Outline with one Examples block per run. Reqnroll then generates it through its own Scenario Outline support, and the Cucumber messages (Gherkin document, pickles) are built from the same rewritten feature as the code. The `.feature` file itself is not changed. It uses the SDK's document hook (`GenerationInterceptor.TransformDocument`).

For a tag with a limit, the generated test method body is also wrapped in `Ohirok.Repeat.Manager.GateAsync`, which takes a place in the scenario's gate and hands it to the scenario's container; Reqnroll disposes the container after the `AfterScenario` hooks, which frees the place.

## See also

- [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md): `TransformDocument` and the other generator hooks.
