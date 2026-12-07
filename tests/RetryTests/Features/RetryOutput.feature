@noisy
Feature: Output of retried steps

  Scenario: a retried step writes output in every try
    #retry:2
    When a noisy operation fails 2 times <TestId_NoisyStep>
    Then success

  Scenario: a retried block writes output in every attempt
    #retryblock:2
    When a noisy operation fails 1 time <TestId_NoisyBlock>
    And success
    #end
    Then success
