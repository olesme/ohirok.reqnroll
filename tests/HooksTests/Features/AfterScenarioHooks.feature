Feature: AfterScenario hooks that pass
  With every [AfterScenario] hook passing, nothing changes.

  @cleanups_pass
  Scenario: A scenario whose AfterScenario hooks all pass, passes
    Given a step that passes
