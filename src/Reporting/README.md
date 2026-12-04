# Ohirok.Reporting

Reporting packages for Reqnroll: HTML report generation, attachments, history, and multi-run combining.

Part of [Ohirok Project](https://github.com/olesme/ohirok.reqnroll/blob/main/README.md) — a plugin-authoring SDK and a set of Reqnroll plugins.

## How it works

The reporting stack turns a Reqnroll run into a navigable HTML document you can open after the run or inspect while troubleshooting.

The core flow is:

1. `Ohirok.Reporting.ReqnrollPlugin` registers the `ohirokReport` formatter in Reqnroll.
2. The formatter emits the raw Cucumber Messages stream to `.ndjson`.
3. `Ohirok.Reporting.Core` builds the report model and renders a standalone HTML file.
4. Optional history plugins persist run snapshots; the report page derives health statuses such as `New`, `Flaky`, `Regressed`, `Broken`, `Fixed`, and `Passing` from them.

## Installation

```bash
dotnet add package Ohirok.Reporting.ReqnrollPlugin
```

Then enable the formatter in `reqnroll.json`:

```json
{
  "formatters": {
    "ohirokReport": { "outputFilePath": "report/ohirok-report.ndjson" }
  }
}
```

The formatter writes the `.ndjson` file during the run and produces a sibling `.html` report when the run finishes.

### Without the HTML report

When only [`Ohirok.Reporting.Combine`](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/Ohirok.Reporting.Combine/README.md)
produces the report, `"html": false` keeps the `.ndjson` and `.images.json` and writes no `.html`:

```json
{ "formatters": { "ohirokReport": { "outputFilePath": "report/ohirok-report.ndjson", "html": false } } }
```

Reqnroll's environment variable overrides the formatter's options, so a pipeline can do it without changing
`reqnroll.json`: `REQNROLL_FORMATTERS_ohirokReport="outputFilePath=report/ohirok-report.ndjson;html=false"`. Without an
HTML file, history keeps no archived copy of it; `runUrl` still applies.

### A report per run

`outputFilePath` takes Reqnroll's placeholders (Reqnroll 3.3 and later), and the `.html` follows the `.ndjson`'s name,
so each run can keep its own report instead of overwriting the last one:

```json
{ "formatters": { "ohirokReport": { "outputFilePath": "report/run_{timestamp}.ndjson" } } }
```

gives `report/run_2026-11-28_20-26-22.ndjson` and `.html` (the time is UTC). `{env:NAME}` inserts an environment
variable. `{buildNumber}`, `{revision}`, `{branch}` and `{tag}` come from the CI build Reqnroll detects; in Reqnroll
3.3.4, `{buildNumber}` outside such a build fails every test of the run (a `NullReferenceException` in
`VariableSubstitutionService`), so use it only in CI configuration. Note the different syntax of `reporting.title`
below: `${NAME}`.

This also keeps the first run when a runner re-runs failed tests in a new process (VSTest's rerun, a pipeline retry):
each round writes its own file, and [`Ohirok.Reporting.Combine`](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/Ohirok.Reporting.Combine/README.md)
merges a base run and its reruns into one report with every attempt.

## Report configuration

The look and content of the report are configured in the `reporting` section of `reqnroll.json`. Every key is optional.

```json
{
  "reporting": {
    "title": "Checkout suite - build ${BUILD_NUMBER}",
    "css": "midnight-blue",
    "defaultTheme": "dark",
    "filters": []
  }
}
```

| Key | Default | Meaning |
| --- | --- | --- |
| `title` | `"Ohirok Report"` | Report title, shown in the browser tab, the page header and as the run's root node. `${ENV_VAR}` references are replaced with the value of that environment variable; an undefined variable becomes an empty string. An empty result falls back to the default. |
| `css` | none | Extra CSS appended after the built-in stylesheet, so it overrides the theme variables (or any selector) through the cascade. The value is either the name of a built-in theme or a file path (see below). |
| `template` | built-in template | Full replacement of the HTML shell (`report-template.html`). The value is a file path; no built-in template names exist yet. |
| `js` | built-in script | Full replacement of `report.js`. The value is a file path; no built-in script names exist yet. |
| `defaultTheme` | browser preference | `light` or `dark` (case-insensitive): the theme the report opens with before the viewer has toggled it. A theme the viewer picked earlier still wins. Any other value means the browser's `prefers-color-scheme` decides. |
| `timeFormat` | `24h` | `24h` or `12h`. Applies to every date and time in the report (generation time, run start and finish, history entries), so they never mix clock styles. |
| `locale` | `en-GB` | BCP 47 locale for month and day names and date order, e.g. `en-US` or `uk-UA`. The clock style still follows `timeFormat`. |
| `expandAttachments` | `["info", "warning", "error"]` | Attachment kinds shown open, with no disclosure around them: `info`, `warning`, `error` (callouts), `image`, `html`, `log` (`WriteLine` text), `text` (text files such as `.log` or `.json`), `media` (video and audio), `file`, or `all`. `[]` folds everything. An embed's own `expanded: true/false` wins. |
| `excludeFromStatistics` | `["NotRun"]` | Statuses left out of totals and percentages; they stay listed with their count. The reader can change it under *Count in statistics* in the status filters. `[]` counts everything. |
| `descriptions` | `"markdown"` | `"text"` shows feature-file descriptions as written. See [Descriptions](#descriptions). |
| `imageBase` | none | What relative image and link paths of descriptions are appended to. `${ENV_VAR}` is substituted. |
| `embedImagesFrom` | none | The folder feature paths start from; relative to the test assembly. Embeds the description images in the report. `${ENV_VAR}` is substituted. |
| `filters` | `[]` | Tag-based filter groups shown in the report; see [Custom filters](#custom-filters). |

### Themes and overrides

`css`, `template` and `js` share one resolution rule: the value is first compared (case-insensitively) with the names of the built-in assets of that kind, and otherwise treated as a file path. A relative path is resolved against the current working directory of the process that renders the report (the test process for the formatter, the shell for `Ohirok.Reporting.Combine`). A value that matches no built-in name and no existing file is ignored, and the built-in default is used.

Built-in `css` themes, embedded from `src/Reporting/Ohirok.Reporting.Core/Rendering/Assets/Themes/`:

- `ultraviolet`
- `cucumber-green`
- `midnight-blue`
- `chocolate-brown`

A stylesheet can use a font that ships with the report through `url("ohirok-asset:Fonts/<file>")`: the asset is inlined as a `data:` URI, so the report stays one file and works offline. Bundled now, each under the SIL Open Font License 1.1 with its license text next to it in `Rendering/Assets/Fonts/`: Geist and Geist Mono (`ultraviolet`, about +150 KB to a report rendered in it) and Barlow (`midnight-blue`, about +90 KB).

`css` is the sync-safe way to restyle the report: it never copies the base files, so it keeps working as the built-in report changes. `template` and `js` are full forks with no automatic sync; track [the assets changelog](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/Ohirok.Reporting.Core/Rendering/Assets/CHANGELOG.md) if you maintain one. The [report showcase](https://github.com/olesme/ohirok.reqnroll/blob/main/examples/ReportShowcase/README.md) renders the same runs in every built-in theme and in a theme of its own loaded by path.

### Template tokens

A `template` replacement is a plain HTML file. The generator replaces these tokens in it:

| Token | Replaced with |
| --- | --- |
| `{{ohirok:title}}` | The resolved `title`, HTML-encoded. |
| `{{ohirok:generatedDate}}` | The generation timestamp, HTML-encoded. |
| `{{ohirok:defaultTheme}}` | `light`, `dark`, or an empty string when `defaultTheme` is not set to one of them. Meant for a JavaScript string literal. |
| `{{ohirok:imageBase}}` | The resolved `imageBase`, HTML-encoded, for `<meta name="ohirok-image-base">`. |
| `{{ohirok:css}}` | The built-in `report.css`. |
| `{{ohirok:themeCss}}` | The content resolved from `css`, or an empty string. |
| `{{ohirok:js}}` | The built-in `report.js`, or the content resolved from `js`. |
| `{{ohirok:json}}` | The report data: JSON, gzipped and base64-encoded. The built-in script reads it from `<script type="application/gzip+base64" id="ohirok-report-data">`. |

The built-in `report-template.html` is the reference for where each token goes. A template that leaves out `{{ohirok:themeCss}}` ignores `css`; one that leaves out `{{ohirok:defaultTheme}}` ignores `defaultTheme`. `examples/ReportShowcase/Customization/` contains a sample template and a sample theme, both loaded by file path.

## Features

- a tree view for features, rules, outlines, examples, retries, and attempts;
- searchable/filterable report content;
- passed-with-warnings states for retries, expected failures, skipped steps and reported hook failures (see
  [Plugin outcomes in other reporters](#plugin-outcomes-in-other-reporters));
- attachments and embeds for logs, screenshots and custom HTML;
- built-in theme overrides and template overrides;
- per-run history health with pluggable storage backends;
- combined multi-run reports via `Ohirok.Reporting.Combine`.

## Living documentation

The report doubles as living documentation of the feature files, in place of SpecFlow+ LivingDoc: every feature, rule,
scenario and outline from the run, with their descriptions, tags, doc strings, data tables and Examples tables, in a tree
you can search and filter by tag, each scenario with its latest result next to its text. Scenarios that were in the run
but did not execute (for example `@ignore`) are listed as *Not run*, so they stay documented.

A minimal setup that publishes it from every CI run (GitHub Actions here; see [Viewing reports in CI](#viewing-reports-in-ci)
for the others):

```json
{
  "formatters": { "ohirokReport": { "outputFilePath": "report/living-doc.ndjson" } },
  "reporting": {
    "title": "Checkout - living documentation (${GITHUB_REF_NAME})",
    "filters": [
      {
        "name": "Area",
        "options": [
          { "label": "Checkout", "match": "@checkout" },
          { "label": "Payments", "match": "@payments" },
          { "label": "Delivery", "match": "@delivery" }
        ]
      }
    ]
  }
}
```

```yaml
- run: dotnet test
- uses: actions/upload-artifact@v4
  if: always()
  with:
    name: living-doc
    path: "**/report/living-doc.html"
```

Several test projects become one document with [`Ohirok.Reporting.Combine`](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/Ohirok.Reporting.Combine/README.md)
(one top-level node per project), and a history plugin adds how each scenario behaved over the last runs. The document
is built from a run: features excluded from it (by a test filter, say) are not in it.

## Descriptions

Descriptions of features, rules, backgrounds, scenarios, outlines and examples are rendered as Markdown. Line breaks are
kept, the common indentation is removed and HTML is shown as text. The syntax has to be Gherkin too:

```gherkin
Feature: Create order

  Business requirements
  =====================

  The order **must** have:

  - a customer
  - an available product

  Workflow
  --------

  ![Order workflow](Images/order-workflow.png)
```

| Write | Not | Because Gherkin |
| --- | --- | --- |
| a heading underlined with `===` or `---` | `# Heading` | reads the line as a comment, and editors on older Gherkin mark the text after it as an error |
| lists with `-`, `+` or `1.` | `*` | reads `*` as a step in a background or scenario |
| tables outside `Examples` | a table in an `Examples` description | takes it for the examples table |
| lines starting with other characters or words | `@` or a step keyword | reads tags and steps |

Bold, italics, `code`, fenced blocks, quotes, tables, links and images are supported.

### Images

A relative path starts at the feature file's folder.

- **Linked** (default): the report points at the path, relative to the report file. `imageBase` puts something before it,
  for images published elsewhere: `https://account.blob.core.windows.net/docs/${BUILD_ID}`, or with a `{path}`
  placeholder for a signed URL, `https://host/docs/{path}?sig=${SIGNATURE}`. It is written to
  `<meta name="ohirok-image-base" content="…">`, which a pipeline can also rewrite in the finished file.
- **Embedded**: set `embedImagesFrom` to the test project folder (relative to the test assembly's folder, for example
  `"../../.."`). PNG, JPEG, GIF, SVG and WebP files under that folder are put into the report, each content once. A file
  that is missing or outside the folder is reported on the error output and left linked.

With `embedImagesFrom` set, a run also writes `<name>.images.json` beside its `.ndjson`. Keep the two together:
`ohirok-report-combine` reads it, so combining needs no sources. For an `.ndjson` without it, give the sources of that
run:

```bash
ohirok-report-combine --name "Smoke" --ndjson smoke.ndjson --source-root tests/Smoke \
                      --name "Regression" --ndjson regression.ndjson --source-root tests/Regression --out all.html
```

## Attachments

Everything a step or hook attaches is shown under it:

- `IReqnrollOutputHelper.WriteLine` text, as a log block;
- `AddAttachment(path)` files: images inline (with expand and download), video and audio with a player, small
  text files (`.txt`, `.log`, `.json`, `.xml`, `.csv`, `.yaml`, `.md`, up to 256 KB) as a text preview, `.html`
  files as a sandboxed page preview (no scripts), and any other file as a download card;
- the Ohirok embeds from `Ohirok.PluginChains.Common.Reporting`: `EmbedImage`, `EmbedImageUrl`, `EmbedHtml`
  (links to bugs or backlog items, tables, any markup) and `EmbedInfo` / `EmbedWarning` / `EmbedError` callouts.

The showcase's *Every kind of attachment* feature (`examples/ReportShowcase`) shows each of them.

### A screenshot when a step fails

An `AfterStep` hook runs after the failing step too, so it can attach a screenshot to that step. With Playwright (any
driver that returns the image works the same):

```csharp
using Ohirok.PluginChains.Common.Reporting;

[Binding]
public class Screenshots(ScenarioContext scenario, IReqnrollOutputHelper output, IPage page)
{
    [AfterStep]
    public async Task OnFailure()
    {
        if (scenario.TestError == null) return;
        output.EmbedImage(await page.ScreenshotAsync(), ".png");   // in the report, no file to clean up
    }
}
```

`output.AddAttachment(path)` with a saved file gives the same result.

## Scenario status

A scenario's status is the one the test runner reports. A failing hook fails the scenario even when every step
passed (a broken cleanup is a red test in NUnit, MSTest, xUnit and TUnit too); the report shows which hook failed.
Steps a plugin adds to the generated test - for example Catchy's end-of-scenario soft-assertion flush (installed with SoftAssert), shown with the `*`
keyword - count like any other step. A scenario that passed only after a retry, with a skipped step, or with a
plugin-reported issue is shown as *passed with warnings*. To have failing cleanup hooks reported instead of failing the
test, use [HookFailure](https://github.com/olesme/ohirok.reqnroll/blob/main/src/HookFailure/README.md) with
`"result": "report"`. How each plugin's outcomes look here and in other reporters:
[Plugin outcomes in other reporters](#plugin-outcomes-in-other-reporters).

A failing `[BeforeFeature]` hook fails every test of the feature in the runner, and the report shows each of those
scenarios failed by it: the hook with its error under *Before hooks*, the steps not run. Reqnroll writes no test for
them, only the hook's result, so a scenario of that feature excluded from the run by a filter is shown the same way;
an `@ignore`d one stays *Not run*.

Hooks outside scenarios are shown where they belong: `[BeforeFeature]`/`[AfterFeature]` on the feature,
`[BeforeTestRun]`/`[AfterTestRun]` on the run, each block open when a hook in it failed, and every failed one is listed on
the front page under *Hooks that failed outside scenarios*. They count like in the runner: a failed `[BeforeTestRun]`
fails every test, and Reqnroll then writes no scenario at all, so the run is shown failed with that hook as the reason;
a failed `[AfterFeature]` or `[AfterTestRun]` leaves the tests passed (the runner reports a teardown error), so the
scenarios stay passed. Reqnroll reports feature hooks as test-run hooks; the report tells them apart by when they ran, and
an untagged After hook in a run of a single feature, which could be either, is labelled *AfterFeature or AfterTestRun*.

Steps run from a `Background` are shown in their own *Feature background* and *Rule background* sections, with the
keywords as written, and a line above the scenario's name tells its feature, rule, outline and examples row. A block of
hooks says how many ran and how many left output; when some did, the quiet ones wait behind *show all*, and each keeps
its number in the run order. A block with a failed hook shows all of them.

Steps that did not run keep their place in the scenario with their own status: the steps after a failure as
*skipped*, a step without a binding as *undefined*, one that threw `PendingStepException` as *pending*. Scenarios of the
run that did not execute (`@ignore`, or excluded) are shown as *Not run*.

## Plugin outcomes in other reporters

*Passed with warnings* and the issues behind it are this report's: the Ohirok plugins write them as markers in the scenario's
output, which this report (and any tool built on the SDK's report signals) reads. The test runner and the other
reporters (Reqnroll's HTML report, the Cucumber Messages file, ReportPortal, Allure) know only Reqnroll's statuses: they
show such a scenario as plainly passed, with the plugin's notes, at best, as text in the output.

| Plugin, outcome | Test runner | Cucumber messages, Reqnroll's HTML report, other formatters | Ohirok report |
| --- | --- | --- | --- |
| [Retry](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Retry/README.md): the scenario passed after a retry | passed | every attempt, the earlier ones as retried, the last one passed | *passed with warnings* (`RetrySucceeded`), every attempt shown |
| Retry: a step or block passed after a retry | passed | the step passed; the failed attempts in its output | *passed with warnings* (`RetrySucceeded`) |
| Retry: the time budget ran out | failed | failed | failed, with a `RetryTimedOut` issue |
| [XFail](https://github.com/olesme/ohirok.reqnroll/blob/main/src/XFail/README.md): a failure that was expected or allowed | passed | the step passed; the caught exception in its output | *passed with warnings* (`ExpectedFailure`) |
| XFail: an expected failure did not happen | failed | failed (`XFailUnexpectedPassException`) | failed, with an `XFailPassed` issue |
| [SoftAssert](https://github.com/olesme/ohirok.reqnroll/blob/main/src/SoftAssert/README.md): soft failures (default) | failed | failed, on the added step *the soft assertion failures are reported* | failed, with a `SoftAssertUnflushed` issue |
| SoftAssert: soft failures with a `FlushAction` that only reports | passed | passed; the failures in the output | *passed with warnings* (`SoftAssertUnflushed`) |
| [Parallel](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Parallel/README.md): a parallel step failed | failed | the step passed; the failure on the added step *the parallel steps are completed* (a script gives the step its result) | failed, on the parallel step itself and on the added step |
| [Ignore](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Ignore/README.md): a step skipped with `#ignore` | passed | the step passed, or skipped with `markSkippedInReport`; `-> skipped: <reason>` in its output | *passed with warnings* (`StepSkipped`) |
| Ignore: a scenario ignored with an alias | ignored, with the reason | not run | *Not run*, with its tags |
| [HookFailure](https://github.com/olesme/ohirok.reqnroll/blob/main/src/HookFailure/README.md): cleanup hooks failed (default) | failed, naming every failed hook | failed, on the last hook; the earlier failed hooks as passed steps with their error in the output | failed, with a `HookFailed` issue per failed hook |
| HookFailure: cleanup hooks failed, `"result": "report"` | passed | passed; the errors in the hooks' output | *passed with warnings* (`HookFailed`) |

## History and health

Historical comparisons use the `reportingHistory` section in `reqnroll.json` and the `Ohirok.Reporting.History.*` packages.

```json
{
  "reportingHistory": {
    "enabled": true,
    "autoCreateDb": true,
    "historyWindow": 4,
    "historyDisplayWindow": 10,
    "dbPath": "reporting-history.db",
    "runArchiveDirectory": "report/history-archive",
    "pipelineRunId": "${GITHUB_RUN_ID}"
  }
}
```

All history settings are optional. The selected backend determines whether it needs a path or connection string, but the defaults below apply when omitted.

| Setting | Default | Meaning |
| --- | ---: | --- |
| `enabled` | `true` | Enables run-history collection and health analysis. |
| `autoCreateDb` | `true` | Creates the storage database/file automatically when the backend supports it. |
| `historyWindow` | `4` | Number of recent runs used for health analysis. |
| `historyDisplayWindow` | `null` => falls back to `historyWindow` | Number of prior runs shown in the UI history strip/trend. |
| `runArchiveDirectory` | `null` | Directory each run's HTML report is copied into as `<RunId>.html`, so a history dot links to that archived run. A relative path is relative to the process working directory. When unset, history dots are not clickable. |
| `runUrl` | `null` | Where the pipeline publishes this run's full report (absolute URL, or a path relative to later reports). `${ENV_VAR}` references are resolved, e.g. `"https://ci.example/runs/${GITHUB_RUN_ID}/ohirok-report.html"`. Recorded with the run so history dots and the *Full report* link point at it; takes precedence over `runArchiveDirectory`. |
| `pipelineRunId` | `null` | Logical id of the run. `${ENV_VAR}` references are resolved like in `title`, so one `reqnroll.json` can say `"${GITHUB_RUN_ID}"` and serve every build. Runs saved with the same id are merged into one history row. When unset or empty, every run gets a random id. |
| `dbPath` / `filePath` / `connectionString` | SQLite: `reporting-history.db`; filesystem: `reporting-history.ndjson`; SQL-based backends: none by default | Storage-specific connection/path configuration required by the selected adapter. |

Backend-specific values such as `dbPath`, `filePath`, or `connectionString` are only required when the selected backend needs them. For example, SQLite can safely use a default local file such as `reporting-history.db`, while SQL Server/PostgreSQL/MySQL/Mongo/Cosmos/Redis require a real connection string or endpoint-specific configuration.

### Links from history to full reports

The history stores scenario outcomes, not reports. A history dot or *Full report* link points at an earlier run's
full report only when that report really exists somewhere the reader can open it:

| Setup | What the history links to |
| --- | --- |
| Neither `runUrl` nor `runArchiveDirectory` | Nothing: dots and history rows show the outcome only, with no link. |
| `runArchiveDirectory` | The copy of each run's report in that directory, by a path relative to the report. Works when the archive travels with the history and the reports (a local machine, or a CI cache/artifact that keeps the whole `report/` folder). |
| `runUrl` (recommended in CI) | The address the pipeline publishes each run's report at, built from CI variables, e.g. `"https://<storage>/reports/${BUILD_BUILDID}/ohirok-report.html"` or the run's artifact page. |

Only runs saved with a link get one; older runs saved without it stay link-less rather than pointing at a report
that was never kept.

### Reruns of failed scenarios

A common CI pattern runs the suite, then reruns only the failed scenarios in a second test process. Without `pipelineRunId` the history gets two rows for that build: a full one and a partial one. With `pipelineRunId` set to a value both processes share (for example `"${GITHUB_RUN_ID}"` or `"${BUILD_BUILDID}"`), the second save finds the row of the first and merges its scenarios into it, so the build stays one entry in the history.

This is independent of `Ohirok.Reporting.Combine`: `pipelineRunId` keeps the history store clean, while Combine renders several `.ndjson` files (including a base run and its reruns) as one HTML report.

To see a build and its reruns in **one report**, pass the base run's `.ndjson` and each rerun's `.ndjson` to
`Ohirok.Reporting.Combine` under the same `--name` (oldest first). The rerun attempts are merged into their scenarios
and labelled *rerun 1*, *rerun 2*, ..., shown next to the first attempts the same way retries are, so a scenario that
passed only on a rerun reads as such (and counts as *passed with warnings*). Results of different test projects or builds are
combined differently - each with its own `--name`, as separate top-level nodes. Both are described in the
[Combine README](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Reporting/Ohirok.Reporting.Combine/README.md).

The history model is intentionally pluggable: a storage adapter can be SQLite, file system, SQL Server, PostgreSQL, MySQL, MongoDB, Redis, Cosmos DB, or a custom implementation.

If more than one history storage plugin is registered in the same application, the runtime will not silently write to multiple backends at once. The configured proxy rejects duplicate storage registration unless the caller explicitly replaces the active one, so the failure is explicit and the reason is clear.

## Custom filters

You can add custom filters based on tags. For example:

```json
{
  "reporting": {
    "title": "Ohirok Reporting Demo",
    "filters": [
      {
        "name": "Severity",
        "options": [
          { "label": "Critical", "match": "@severity:critical", "bg": "#c62828", "fg": "#ffffff" },
          { "label": "Major", "match": "@severity:major", "bg": "darkorange", "fg": "#ffffff" },
          { "label": "Minor", "match": "@severity:minor", "bg": "rgb(96, 125, 139)", "fg": "#ffffff" }
        ],
        "otherLabel": "Unspecified"
      },
      {
        "name": "Priority",
        "options": [
          { "label": "P1", "match": "@p1", "bg": "#6a1b9a", "fg": "#ffffff" },
          { "label": "P2", "match": "@p2", "bg": "#1565c0", "fg": "#ffffff" }
        ]
      }
    ]
  }
}
```

By default a scenario lands in one option of every group: the first option whose `match` pattern matches one of its tags or step hashtags, or the group's "other" bucket when none does. A pattern matches a tag written with or without `@` (`@p1` and `p1` both work), a step hashtag written with `#`, is case-insensitive, and supports the `*` and `?` wildcards.

With `"allowMultipleMatches": true` it lands in every option that matches. Filtering by any of them shows the scenario,
excluding any of them hides it, and totals still count it once.

A group with `match` and no `options` takes its options from the tags: one per value found after the prefix, across all
runs of the report, ignoring case. A scenario with several such tags is in each of them.

```json
{ "reporting": { "filters": [ { "name": "Area", "match": "@area:*", "otherLabel": "Unspecified" } ] } }
```

| Key | Default | Meaning |
| --- | --- | --- |
| `name` | `""` | Group name shown in the report. |
| `allowMultipleMatches` | `false` | A scenario gets every matching option, not only the first. |
| `match` | none | A tag or `#` hashtag prefix ending in `*`; replaces `options`. |
| `bg` / `fg` | `"#546e7a"` / automatic | Colors of the options found through `match`. |
| `options[].label` | `""` | Option label. |
| `options[].match` | `""` | Tag or hashtag pattern. |
| `options[].bg` / `options[].fg` | `"#9e9e9e"` / automatic | Background and text color of the option's badge; any CSS color. Without `fg` the text is black or white, whichever is readable on `bg`. |
| `otherLabel` | `"Other"` | Label of the bucket for scenarios no option matches. |
| `otherBg` / `otherFg` | `"#9e9e9e"` / automatic | Colors of that bucket. Without `otherFg` the text is black or white, whichever is readable on `otherBg`. |

## Links to bugs and backlog items

The report has no built-in mapping from tags such as `@bug:1337` or `@pbi:4821` to tracker URLs. Such links are added by a small hook in your own project: it reads the scenario's tags and writes the links with `EmbedHtml`, which the report renders next to the scenario. Because the hook is yours, it can point at any tracker and add whatever you need, for example a "report a bug" link that only appears when the scenario failed.

[`EvidenceSteps.cs`](https://github.com/olesme/ohirok.reqnroll/blob/main/examples/ReportShowcase/Showcase.Steps/EvidenceSteps.cs) in the report showcase is a complete example, and the embed API is described in the [PluginChains SDK README](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md#reporting-signals).

## Viewing reports in CI

The report data is stored compressed and unpacked by the browser: Chrome or Edge 80, Firefox 113, Safari 16.4 or later.

The report is one self-contained HTML file, so any CI system that can keep a file can show it. When it is shown inside a
frame (a pipeline tab, Jenkins HTML Publisher, ...), the report gets an extra button in its header that reopens it in a
window of its own, outside the CI page's chrome.

- **Azure DevOps:** publish the HTML as a pipeline artifact (`PublishPipelineArtifact`) and open it from the run's
  artifacts. A results tab inside the run, like the one SpecFlow+ LivingDoc had, needs an Azure DevOps extension; there
  is none yet - please open an issue if you need it.
- **GitHub Actions:** upload it with `actions/upload-artifact`, or publish it to GitHub Pages for a link that opens in
  the browser.
- **GitLab:** keep it as an artifact and link it from the merge request with `artifacts:expose_as`, or publish it with
  GitLab Pages.
- **TeamCity:** add the HTML file as a report tab (*Report tabs* in the project settings) - it then shows on every build.
- **Jenkins:** HTML Publisher shows it, but Jenkins' default Content Security Policy blocks the report's script; relax
  `hudson.model.DirectoryBrowserSupport.CSP` for the job or open the archived file directly.

## Examples and demo

[`examples/ReportShowcase/`](https://github.com/olesme/ohirok.reqnroll/blob/main/examples/ReportShowcase/README.md) is the
place to evaluate the report: four test projects on four runners, run over several simulated builds, give every
report you can get - each theme, a single-feature edge case, a 2000-test suite, history across builds, two projects
and a base run with its rerun combined into one. One command (`showcase.ps1`) produces them all, and every change to
`main` publishes them as the **[live showcase](https://olesme.github.io/ohirok.reqnroll/report-showcase/)**.

## Implementation references

The actual implementation is split across the package set:

- `src/Reporting/Ohirok.Reporting.ReqnrollPlugin/OhirokReportFormatterPlugin.cs` — registers the formatter with Reqnroll
- `src/Reporting/Ohirok.Reporting.ReqnrollPlugin/OhirokReportFormatter.cs` — runtime formatter and output lifecycle
- `src/Reporting/Ohirok.Reporting.Core/Config/ReportingSection.cs` — the `reporting` configuration section
- `src/Reporting/Ohirok.Reporting.Core/Rendering/ReportHtmlGenerator.cs` — HTML rendering and template/theme override resolution
- `src/Reporting/Ohirok.Reporting.History.Core/ReportHistoryConfigBase.cs` — the `reportingHistory` configuration section
- `src/Reporting/Ohirok.Reporting.History.Core/IReportHistoryStorage.cs` — history storage contract
- `src/Reporting/Ohirok.Reporting.Combine/Program.cs` — CLI tool for merging runs into one report

## Related documentation

- [PluginChains SDK](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PluginChains.Sdk/README.md): the reporting signals (`ReportIssue`, `Embed*`) that this report consumes
- [StepHashtags](https://github.com/olesme/ohirok.reqnroll/blob/main/src/StepHashtags/README.md): step-level metadata shown in the report
- [XFail](https://github.com/olesme/ohirok.reqnroll/blob/main/src/XFail/README.md): expected-failure semantics
- [Retry](https://github.com/olesme/ohirok.reqnroll/blob/main/src/Retry/README.md): retry-aware report states and scenarios
- [SoftAssert](https://github.com/olesme/ohirok.reqnroll/blob/main/src/SoftAssert/README.md): soft failures fail the scenario on an added step; with a `FlushAction` that only reports, "passed with warnings"
- [PersistentCleanup](https://github.com/olesme/ohirok.reqnroll/blob/main/src/PersistentCleanup/README.md): durable cleanup model that complements the history model
