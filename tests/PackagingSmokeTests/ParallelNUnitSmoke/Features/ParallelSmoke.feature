Feature: Parallel steps from the package

    Scenario: parallel steps run at the same time
        #parallel
        Then left meets the other
        #parallel
        Then right meets the other
        #flushparallel
        Then both have finished
