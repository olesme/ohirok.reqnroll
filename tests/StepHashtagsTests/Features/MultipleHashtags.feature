Feature: Multiple hashtags per step
Scenario: Step with many hashtags
    #tag1
    #tag2
    #tag3
    Given step validates hashtag count is 3

@/"\n
Scenario: Hashtags with special characters
    #tag1
    #tag2
    #tag3 #@/"\n
    Given step validates hashtag count is 4
    #tag1
    #tag2
    #tag3
    And step validates hashtag count is 3

Scenario: Hashtags with values
    #retry:3
    #timeout:5000
    Given step validates hashtag "retry" has value "3"
    #retry:3
    #timeout:5000
    And step validates hashtag "timeout" has value "5000"
