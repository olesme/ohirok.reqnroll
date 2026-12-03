Feature: Parallel steps

Scenario: parallel steps run at the same time
    #parallel
    Then alpha meets 2 others
    #parallel
    Then beta meets 2 others
    #parallel
    Then gamma meets 2 others
    Then the next step runs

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
