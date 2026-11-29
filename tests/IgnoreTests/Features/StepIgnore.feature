Feature: Ignoring steps

    reqnroll.json: #ignore:bug = "Known product defect", #ignore:flaky without a reason. A [BeforeStep] hook records the
    reason each step is skipped with ("-" when it runs); a step that must not run fails if it does.

Scenario: A step with #ignore is skipped and the scenario goes on
    # The carrier API is not connected yet: #ignore
    When this step must not run
    When this step runs
    Then the skip reasons were "#ignore | - | -"

Scenario: A configured hashtag skips with its reason
    #ignore:bug
    When this step must not run
    Then the skip reasons were "Known product defect | -"

Scenario: A configured hashtag without a reason gives its name
    #ignore:flaky
    When this step must not run
    Then the skip reasons were "ignore:flaky | -"

Scenario: A hashtag that is not configured skips nothing
    #ignore:other
    When this step runs
    Then the skip reasons were "- | -"

Scenario: A step skipped from code gets the given reason, for that step only
    # Needs a desktop session, so #local-only
    When this step must not run
    When this step runs
    Then the skip reasons were "local-only step | - | -"
