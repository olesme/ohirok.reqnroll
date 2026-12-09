Feature: Sequential runs

  The runs of one scenario go one after another while the other scenarios run freely.

  @sequential @repeat:4
  Scenario: Runs one by one
    When the scenario works for a moment
    Then at most 1 of its runs ran together

  @parallel:max:1 @repeat:3
  Scenario: Runs one by one, said as a limit
    When the scenario works for a moment
    Then at most 1 of its runs ran together
