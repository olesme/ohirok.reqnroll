@tracing
Feature: Tracing
  Every run, feature, scenario, step and hook is a span, and a step's or hook's span is current while its method runs.

  Scenario: Steps are spans under their scenario, under the feature, under the run
    Given a step that does nothing
    When the step starts an activity of its own
    Then the step "Given a step that does nothing" is a span under this scenario
    And the scenario span is under the feature span, which is under the run span

  Scenario: An activity started in a step is under the step's span
    When the step starts an activity of its own
    Then the activity "work in a step" is under the step "When the step starts an activity of its own"

  Scenario: An HTTP call from a step carries the step's trace context
    When the step calls a local HTTP endpoint
    Then the endpoint received a traceparent of this scenario's trace, from the step span

  @hook_span
  Scenario: A hook is a span, and an activity started in it is under the hook's span
    Then the hook "BeforeScenario TracingSteps.WorkInAHook" is a span under this scenario
    And the activity "work in a hook" is under the hook "BeforeScenario TracingSteps.WorkInAHook"

  Scenario Outline: The scenario span carries the scenario's name and arguments
    Given a step that does nothing
    Then the scenario span has the attribute "test.case.name" "The scenario span carries the scenario's name and arguments"
    And the scenario span has the attribute "reqnroll.scenario.argument.size" "<size>"

    Examples:
      | size  |
      | small |

  @retry:1
  Scenario: A failed attempt is recorded with its error
    When the step fails on the first attempt
    Then the first attempt's step span failed with "first attempt fails"
