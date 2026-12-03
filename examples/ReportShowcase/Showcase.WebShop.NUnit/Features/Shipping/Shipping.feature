@shipping
Feature: Shipping
  How shipping is priced
  ======================

  Shipping is a **zone base price** plus a price per _kilogram_.

  - Orders of 100 EUR or more ship free
  - Weight is rounded up to the next 0.25 kg
    - the parcel itself counts

  Zones
  -----

  | Zone  | Delivery         |
  |-------|------------------|
  | LOCAL | next day         |
  | EU    | 2 to 4 days      |
  | ASIA  | up to two weeks  |

  ![How a shipping cost is built](Images/shipping-price.svg)

  > Prices follow the carrier's published list: [price list](https://example.com/prices).

  Scenario Outline: Shipping to <zone>
    Then shipping to zone <zone> for <kg> kg costs <cost> EUR

    Examples:
      | zone  | kg   | cost  |
      | LOCAL | 0.5  | 3.15  |
      | EU    | 1.0  | 8.10  |
      | UK    | 2.5  | 14.40 |
      | US    | 0.25 | 15.50 |
      | ASIA  | 3.0  | 27.20 |

  Rule: Free shipping from 100 EUR

    The limit is **inclusive**:

    1. the cart total is added up
    2. at `100.00` or more shipping costs nothing

    Scenario: An order above 100 EUR ships free
      Given the customer ships to FR
      And the cart contains 3 x GFT-030
      Then shipping is free

    @severity:major @bug:421
    Scenario: An order of exactly 100 EUR ships free
      Given the customer ships to FR
      And the cart contains 2 x GFT-031
      Then shipping is free

    Scenario: An order below 100 EUR pays for shipping
      Given the customer ships to FR
      And the cart contains 1 x CUP-011
      Then shipping costs 8.22 EUR

  Rule: Live quotes from the carrier

    # The carrier's API is a remote service. It sometimes times out on the first call (the retry absorbs that)
    # and in build 3 it was down altogether - see the history of this scenario.
    @retry:2 @delay:200ms
    Scenario: The carrier's live quote matches the price list
      Given the customer ships to GB
      And the cart contains 1 x KIT-040
      When the carrier is asked for a live quote
      Then the live quote is 14.94 EUR

    Scenario: The carrier quote is retried on its own step only
      Given the customer ships to US
      And the cart contains 2 x CUP-010
      #retry:2 #on:TimeoutException
      When the carrier is asked for a live quote
      Then the live quote is 16.82 EUR
