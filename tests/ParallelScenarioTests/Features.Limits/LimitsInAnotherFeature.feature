Feature: The same group in another feature

  The limiter type of a group is one for the whole assembly, so this feature and Limits.feature share the places of "ui".

  @parallel:group:ui
  Scenario Outline: Browser scenario of the other feature <n>
    When the scenario works for a moment
    Then at most 3 scenarios of the group "ui" ran together

    Examples:
      | n |
      | 1 |
      | 2 |
      | 3 |
      | 4 |
