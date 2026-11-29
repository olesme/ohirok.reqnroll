Feature: Hook failures reported instead of failing
  These projects configure "afterScenario": { "result": "report" }: a failing [AfterScenario] hook is reported as an
  issue and the test passes; the hooks after it still run.

  @reported_by_config
  Scenario: A failing AfterScenario hook is reported and the test passes
    Given a step that passes

  @cleanups_pass
  Scenario: AfterScenario hooks that pass change nothing
    Given a step that passes
