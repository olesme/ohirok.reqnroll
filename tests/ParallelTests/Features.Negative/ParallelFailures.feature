Feature: Parallel steps that fail

Scenario: failures in a group before another step
    #parallel
    Then result alpha arrives after 300 ms
    #parallel
    Then check basket fails after 200 ms
    #parallel
    Then check email fails after 100 ms
    Then the next step runs

Scenario: failure in the last group
    #parallel
    Then check basket fails after 100 ms

Scenario: a step fails while the group is still running
    #parallel
    Then check basket fails after 300 ms
    #parallel
    Then result beta arrives after 99999999999 ms
    #parallel
    Then result gamma arrives after 100 ms

Scenario: steps marked by attribute only
    Then attribute check slow fails after 200 ms
    Then attribute check quick fails after 50 ms
    Then the next step runs

Scenario: an explicit flush stops the scenario there
    #parallel
    Then check basket fails after 100 ms
    Then the parallel steps are completed
    Then the next step runs

Scenario: a flush from step code
    #parallel
    Then check email fails after 100 ms
    Then a step flushes and sees the failure
    Then a step that fails at once

Scenario: a flush marked by hashtag
    #parallel
    Then check basket fails after 100 ms
    #flushparallel
    Then the next step runs

Scenario: soft assert on parallel steps
    #parallel
    #softassert
    Then check basket fails after 200 ms
    #parallel
    #softassert
    Then check email fails after 100 ms
    Then the next step runs
