Feature: Limits and groups

  The tests of a scenario or of a group go at most a few at a time; the other scenarios run freely.

  @parallel:max:3 @repeat:7
  Scenario: Runs three at a time
    When the scenario works for a moment
    Then at most 3 of its runs ran together

  @repeat:6
  Scenario: Runs under the default limit
    When the scenario works for a moment
    Then at most 2 of its runs ran together

  @parallel:group:db
  Scenario Outline: Database scenario <n>
    When the scenario works for a moment
    Then at most 1 scenarios of the group "db" ran together

    Examples:
      | n |
      | 1 |
      | 2 |
      | 3 |
      | 4 |

  @parallel:group:ui
  Scenario Outline: Browser scenario <n>
    When the scenario works for a moment
    Then at most 3 scenarios of the group "ui" ran together

    Examples:
      | n |
      | 1 |
      | 2 |
      | 3 |
      | 4 |
      | 5 |
      | 6 |
      | 7 |

  @parallel:group:ui
  Scenario: A second feature file shares the group
    When the scenario works for a moment
    Then at most 3 scenarios of the group "ui" ran together
