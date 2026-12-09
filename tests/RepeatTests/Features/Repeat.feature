@repeat:3
Feature: Repeated scenarios

Scenario: The feature's count applies to a scenario
	Then the run number is between 1 and 3
	And the step argument "<Repeat>" is the run number

@repeat:2
Scenario: A scenario's own count replaces the feature's
	Then the run number is between 1 and 2

@repeat:2
Scenario Outline: Every row is repeated
	Then the run number is between 1 and 2
	And the step argument "<amount>" is one of 10, 20

	Examples:
		| amount |
		| 10     |
		| 20     |
