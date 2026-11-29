Feature: Hook failures that fail the test
  With the defaults (continue, fail) every [AfterScenario] hook runs and the test fails with their errors; decision
  hooks and the hooks' own attributes change what runs and what fails.

  @first_and_third_fail
  Scenario: FAIL_Every_Hook_Runs_When_Two_Fail
    Given a step that passes

  @middle_fails
  Scenario: FAIL_The_Hook_After_A_Failing_One_Still_Runs
    Given a step that passes

  @last_fails
  Scenario: FAIL_The_Last_Hook_Failing_Fails_The_Test
    Given a step that passes

  @database_down
  Scenario: FAIL_A_Decision_Hook_Stops_The_Remaining_Hooks_Except_RunDespiteFailures
    Given a step that passes

  @dependent_cleanup
  Scenario: FAIL_A_SkipAfterFailure_Hook_Does_Not_Run_After_A_Failure
    Given a step that passes

  @one_reported
  Scenario: FAIL_A_Failure_The_Decision_Hook_Reports_Does_Not_Fail_The_Test
    Given a step that passes
