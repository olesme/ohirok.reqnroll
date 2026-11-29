@warehouse
Feature: Warehouse sync
  The stock comes from the warehouse API. A BeforeFeature hook connects to it once for the feature; in build 3 the API
  is down, the hook fails, and the runner fails every scenario of the feature with the hook's error. An AfterFeature
  hook disconnects; in build 2 it times out, and the scenarios stay passed.

  Scenario: A reservation takes items out of the stock
    When the customer reserves 5 x CUP-010
    Then 20 x CUP-010 remain in stock

  Scenario: Every product starts with a full stock
    Then 25 x CUP-010 remain in stock
