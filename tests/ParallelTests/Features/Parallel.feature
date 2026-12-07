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

Scenario: parallel steps retry each on their own
    #parallel
    #retry:3
    Then counted alpha succeeds on attempt 3 within 120 ms
    #parallel
    #retry:1
    Then counted beta succeeds on attempt 2 within 50 ms
    #parallel
    Then retried gamma succeeds on attempt 2 within 80 ms
    Then no retry context is left

Scenario: a retried block waits for its parallel steps
    #retryblock:3
    #parallel
    Then flaky delta succeeds on attempt 2
    #parallel
    Then result echo arrives after 50 ms
    #end
    Then no retry context is left

Scenario: a retried parallel step keeps its own hashtags
    #parallel
    #retry:3
    Then counted foxtrot succeeds on attempt 3 within 80 ms
    #ignore
    Then a step that fails at once
    Then foxtrot was attempted 3 times

Scenario: default orders settle combinations on one parallel step
    # Retried until it passes, so there is nothing left to soften #retry:3 #softassert
    #parallel
    Then counted golf succeeds on attempt 3 within 40 ms
    # An expected failure is not retried #retry:3 #xfail
    #parallel
    Then counted hotel succeeds on attempt 9 within 40 ms
    # A skipped step is not judged #xfail #ignore
    #parallel
    Then result india arrives after 40 ms
    Then golf was attempted 3 times
    Then hotel was attempted 1 times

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
        Given result alpha arrives after 150 ms
        #parallel
        Given result beta arrives after 50 ms

    Scenario: parallel steps in a background end before the scenario goes on
        Then alpha and beta have arrived

Rule: outlines

    Scenario Outline: output and outline arguments stay with their step
        #parallel
        Then result <name> arrives after <ms> ms
        Then the next step runs

        Examples:
            | name  | ms  |
            | delta | 100 |
