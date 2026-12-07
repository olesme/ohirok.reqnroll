@outputprobe
Feature: Output written between steps

  Reqnroll's reporters keep output only while a step or a hook is open. A step argument transformation runs before its
  step is open, so what it writes stands for anything written between steps.

  Scenario: reaches the reporters from a hook at the end of the scenario
    Given a value written about while it is converted: first
    Then reporters receive "converted first" once, from an open hook, as written after 0 steps

  Scenario: a retried block's steps keep their place in the feature
    #retryblock:2
    When operation fails 2 times <TestId_Place>
    #end
    Then every execution of a step was recorded as that step of the feature

  Scenario: reporters learn what each failed attempt of a block was
    #retryblock:2
    When operation fails 2 times <TestId_Attempts>
    And success
    #end
    Then reporters receive 2 failed attempts of a block of 2 steps
