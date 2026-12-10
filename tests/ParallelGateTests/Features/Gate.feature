Feature: Gates hold tests back

  The runner runs tests at once; the gate of a scenario or of a group lets only a few through.

  @sequential @repeat:4
  Scenario: Runs one by one
    When the scenario works for a moment
    Then at most 1 of its runs ran together

  @parallel:max:2 @repeat:6
  Scenario: Runs two at a time
    When the scenario works for a moment
    Then at most 2 of its runs ran together

  @repeat:6
  Scenario: Runs under the default limit
    When the scenario works for a moment
    Then at most 3 of its runs ran together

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
    Then at most 2 scenarios of the group "ui" ran together

    Examples:
      | n |
      | 1 |
      | 2 |
      | 3 |
      | 4 |
      | 5 |
