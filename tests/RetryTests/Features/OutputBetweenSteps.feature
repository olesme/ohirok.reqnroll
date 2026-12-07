@outputprobe
Feature: Output written between steps

  Reqnroll's reporters keep output only while a step or a hook is open. A step argument transformation runs before its
  step is open, so what it writes stands for anything written between steps.

  Scenario: reaches the reporters from a hook at the end of the scenario
    Given a value written about while it is converted: first
    Then reporters receive "converted first" once, from an open hook, as written after 0 steps
