# Ohirok.Repeat.ReqnrollPlugin

Runs a scenario N times. Tag it `@repeat:10` and you get ten tests, on NUnit, MSTest, xUnit v3 and TUnit, with Cucumber messages that match the tests one to one, so every report (Reqnroll's HTML report, the [Ohirok report](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/README.md), any formatter) shows each run as its own test.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md); built on the [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md), so it works together with the other plugins built on it.

## Installation

```sh
dotnet add package Ohirok.Repeat.ReqnrollPlugin
```

The package only changes how tests are generated: it adds nothing to your test assembly and nothing runs at test time.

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

The tag is moved to the generated Examples blocks, so every generated test carries `repeat:N` and a run can be selected by your test runner's category filter. `@repeat:` without a positive number, or two repeat tags on one level, fail the build with the file and line.

### Sequential or parallel

The runs are ordinary tests, so your test runner decides whether they run at once or one by one, with the settings you already use for parallel execution. The package has no setting of its own for it.

### With Variants

Install [Ohirok.Variants](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Variants/README.md) as well, and every variant is repeated: `@Browser:Chrome @Browser:Firefox @repeat:5` makes ten tests. Repeat runs after Variants by default (see the order below).

## Configuration

```json
{
  "repeat": {
    "generationInterceptorOrder": 2000
  }
}
```

| Setting | Default | Meaning |
| --- | --- | --- |
| `generationInterceptorOrder` | `2000` | Order among the document hooks of other SDK plugins (ascending, each sees the previous one's result). Ohirok.Variants uses `1000`. |

## How it works

The plugin rewrites the parsed feature before anything is generated: a tagged scenario becomes a Scenario Outline with one Examples block per run. Reqnroll then generates it through its own Scenario Outline support, and the Cucumber messages (Gherkin document, pickles) are built from the same rewritten feature as the code. The `.feature` file itself is not changed. It uses the SDK's document hook (`GenerationInterceptor.TransformDocument`).

## See also

- [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md): `TransformDocument` and the other generator hooks.
