@exclusive
Feature: An exclusive feature

  The scenarios of this feature run while the scenarios of Background noise are running; none of them may overlap
  with any other scenario.

  Scenario: A plain scenario
    When the scenario works for a moment
    Then it ran alone

  Scenario: Another plain scenario
    When the scenario works for a moment
    Then it ran alone

  @repeat:3
  Scenario: A scenario with repeated runs
    When the scenario works for a moment
    Then it ran alone
