Feature: AfterScenario hooks that fail
  Every [AfterScenario] hook runs even when one fails; the test fails with their errors.

  @first_and_third_fail
  Scenario: FAIL_Every_AfterScenario_Hook_Runs_When_Two_Fail
    Given a step that passes

  @middle_fails
  Scenario: FAIL_The_Hook_After_A_Failing_One_Still_Runs
    Given a step that passes

  @last_fails
  Scenario: FAIL_Only_The_Last_Hook_Failing_Is_Reported_As_Before
    Given a step that passes
