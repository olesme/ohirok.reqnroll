Feature: Parallel steps

Scenario: parallel steps run at the same time
    #parallel
    Then alpha meets 2 others
    #parallel
    Then beta meets 2 others
    #parallel
    Then gamma meets 2 others
    Then the next step runs

Scenario: synchronous steps run at the same time
    #parallel
    Then alpha blocks until all three run
    #parallel
    Then beta blocks until all three run
    #parallel
    Then gamma blocks until all three run
    Then the next step runs

Scenario: a parallel block ends with its Given/When/Then block
    # The three sources do not depend on each other, load them at once #parallelblock
    Given alpha meets 2 others
    And beta meets 2 others
    And gamma meets 2 others
    Then this step is not parallel

Scenario: a parallel block ends where it is closed
    #parallelblock
    Then alpha meets 1 others
    And beta meets 1 others
    # Both sources answered, from here on one step at a time #endparallel
    And this step is not parallel

Scenario: ignore on the step after a parallel one still applies
    #parallel
    Then result alpha arrives after 300 ms
    #ignore
    Then a step that fails at once

@skipFromCode
Scenario: a step skipped from code after a parallel one stays skipped
    #parallel
    Then result alpha arrives after 300 ms
    Then a step that fails at once

Scenario: expected failures on parallel steps
    #parallel
    #xfail
    Then check basket fails after 200 ms
    #parallel
    #ignore
    Then a step that fails at once
    #xfail
    Then a step that fails at once

@hooked
Scenario: hooks run around the real invocation
    #parallel
    Then result alpha arrives after 100 ms
    Then the hooks saw alpha

Scenario: a flush hashtag with nothing failed adds nothing
    #parallel
    Then result alpha arrives after 100 ms
    #flushparallel
    Then the next step runs

@retry:3
Scenario: a whole scenario is retried when a parallel step fails
    #parallel
    Then flaky basket succeeds on attempt 2
    Then the next step runs

Rule: with a background

    Background:
        #parallel
        Given result alpha arrives after 100 ms

    Scenario: a parallel step in a background
        Then the next step runs

Rule: outlines

    Scenario Outline: output and outline arguments stay with their step
        #parallel
        Then result <name> arrives after <ms> ms
        Then the next step runs

        Examples:
            | name  | ms  |
            | delta | 100 |
