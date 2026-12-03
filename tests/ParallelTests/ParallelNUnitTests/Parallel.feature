Feature: Parallel steps

Scenario: P1 passing group runs concurrently
    Given a started clock
    #parallel
    Then result alpha arrives after 600 ms
    #parallel
    Then result beta arrives after 600 ms
    #parallel
    Then result gamma arrives after 600 ms
    Then less than 1200 ms have passed

Scenario: N1 failures in a group before another step
    #parallel
    Then result alpha arrives after 300 ms
    #parallel
    Then check basket fails after 200 ms
    #parallel
    Then check email fails after 100 ms
    Then the next step runs

Scenario: N2 failure in the last group
    #parallel
    Then check basket fails after 100 ms

Scenario: N3 a step fails while the group is still running
    #parallel
    Then check basket fails after 300 ms
    #parallel
    Then result beta arrives after 99999999999 ms
    #parallel
    Then result gamma arrives after 100 ms

Scenario: N4 steps marked by attribute only
    Then attribute check slow fails after 200 ms
    Then attribute check quick fails after 50 ms
    Then the next step runs

@hooked
Scenario: P2 hooks run around the real invocation
    #parallel
    Then result alpha arrives after 100 ms
    Then the hooks saw alpha

Scenario: N5 an explicit flush stops the scenario there
    #parallel
    Then check basket fails after 100 ms
    Then the parallel steps are completed
    Then the next step runs

Scenario: N6 a flush from step code
    #parallel
    Then check email fails after 100 ms
    Then a step flushes and sees the failure

Scenario: N7 a flush marked by hashtag
    #parallel
    Then check basket fails after 100 ms
    #flushparallel
    Then the next step runs
    Then the hooks saw alpha

Scenario: P3 a flush hashtag with nothing failed adds nothing
    #parallel
    Then result alpha arrives after 100 ms
    #flushparallel
    Then the next step runs
