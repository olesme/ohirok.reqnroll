Feature: How many runs of a repeated scenario are active at once

# Every run counts itself from its first BeforeScenario hook to the end of its last AfterScenario hook and fails
# if more runs than the tag allows are inside that window. The runners that run tests of one class at once (NUnit,
# MSTest and TUnit here, with parallel execution switched on) would fail these scenarios without the gate.

@repeat:8:sequential
Scenario: Sequential runs never overlap
	When the run takes a moment
	Then no more runs are active than the tag allows

@repeat:8:parallel:2
Scenario: Parallel runs stay within the limit
	When the run takes a moment
	Then no more runs are active than the tag allows

@repeat:6:sequential
Scenario Outline: Every row shares the gate of its scenario
	When the run takes a moment
	Then no more runs are active than the tag allows

	Examples:
		| amount |
		| 10     |
		| 20     |

@repeat:4:parallel
Scenario: Parallel without a limit is left to the runner
	When the run takes a moment
	Then the run number is between 1 and 4
