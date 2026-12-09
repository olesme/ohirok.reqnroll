Feature: A group limit from the package

  The group ui allows two scenarios at a time. TUnit runs the scenarios of the feature at once, so the limit is the only
  thing that keeps the third one waiting; the limiter type it names is written by the package's source generator.

  @parallel:group:ui
  Scenario Outline: Browser scenario <n>
    When the scenario holds its place for a moment
    Then at most 2 scenarios of the group ran together

    Examples:
      | n |
      | 1 |
      | 2 |
      | 3 |
      | 4 |
      | 5 |
