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
