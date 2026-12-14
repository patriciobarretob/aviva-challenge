# FullStack / Backend Challenge C# (brief, as received from Israel Garcia, 2026-12-14)

Note: the original page had 4 images (product list screen, create order screen, order creation flow diagram) that are not included here. The flow they describe is: user selects products, clicks "Create order", our Payments API picks the optimal provider, calls it, receives an order number, and registers the order with a reference to that provider. Only one provider is called per order.

## Context and rules

You will build a small system to create and manage payment orders over several external providers. Estimated 4 to 6 hours of effective work. They do not expect everything completed: they prefer something smaller, well solved and well explained.

AI use. You may use Copilot, Claude, ChatGPT, Cursor or whatever you use day to day. They ask for transparency: in the deliverable `AI_USAGE.md` say what you delegated, what you reviewed, and what you discarded or corrected. They will evaluate the judgment with which you used AI.

Afterwards there is a live session on your own code: walk through it together, maybe make live changes, and discuss your decisions. Make sure the project runs locally with a single command.

## The problem

A small system to create and manage payment orders. The API must support:

- Get orders
- Get one order
- Cancel an order
- Pay an order

The Payments Web API connects to an underlying payment provider that actually processes the order. Multiple providers must be supported because commission costs vary by provider depending on the order amount and payment method.

Example payload the Payments API could receive (a proposal, you may change it):

```json
{
  "PaymentMode": "Cash",
  "Products": [
    { "Name": "Laptop Lenovo", "UnitPrice": 2221 },
    { "Name": "Laptop Dell", "UnitPrice": 1200 }
  ]
}
```

The Payments API must talk to the optimal provider, which creates a payment order internally. The provider returns an order number and then our Payments API must register a payment order with a reference to the provider used.

Providers are outside our domain and only reachable through their API. There are 2 different providers and our API only talks to one per order: the cheapest one.

Example payload the Payments API should return after creating the order above:

```json
{
  "OrderId": 12342,
  "Amount": 3421,
  "Fees": [
    { "Name": "Cash Fee", "Amount": 15.00 }
  ],
  "Products": [
    { "Name": "Laptop Lenovo", "UnitPrice": 2221 },
    { "Name": "Laptop Dell", "UnitPrice": 1200 }
  ],
  "...other relevant data...": "",
  "...control data...": ""
}
```

## How to determine the optimal provider

Given the order amount and payment mode, use this table to find the provider with the lowest commission.

| Provider | Payment mode | Fee rule |
|---|---|---|
| PagaFacil | Cash | 15 pesos per transaction |
| PagaFacil | Credit card | 1% of the transaction amount |
| CazaPagos | Credit card | Amount between 0 and 1500 -> 2% |
| CazaPagos | Credit card | Amount greater than 1500 and up to 5000 -> 1.5% |
| CazaPagos | Credit card | Amount greater than 5000 -> 0.5% |
| CazaPagos | Transfer | Amount between 0 and 500 -> 5 pesos |
| CazaPagos | Transfer | Amount greater than 500 and up to 1000 -> 2.5% |
| CazaPagos | Transfer | Amount greater than 1000 -> 2.0% |

If you find cases the table does not fully resolve, make a reasonable decision and document it in `DECISIONS.md`.

## Summary

FullStack position: build the web app and the Web API, with ReactJS or Blazor (frontend) and an ASP.NET Core Web API in C#. Backend only position: only the Web API.

Web app:
- A screen with the product list, supporting creating orders.
- A screen showing created orders in a grid where you can cancel, create an order and get details (full order information).

Payments Web API operations: create order, list orders, get one order, cancel an order, pay an order (really: mark the order as paid).

All Payments Web API operations must be propagated to the optimal underlying provider.

Providers are implemented at:
- PagaFacil: https://app-paga-chg-aviva.azurewebsites.net/swagger
- CazaPagos: https://app-caza-chg-aviva.azurewebsites.net/swagger

Providers are protected by an api key in header `x-api-key`. Test with Swagger; the key is sent by email.

Each provider is an independent API supporting: create order, list orders, get one order, cancel an order, pay an order (mark as paid).

## Something to keep in mind

Providers can change. The architecture must allow signing contracts with other providers and integrating them with minimal changes to the core.

Providers are external services and behave as such: sometimes slow, sometimes intermittent errors. The solution must have a clear position on:

- Provider failures: timeouts and retry policy. Explain when you retry and when you do not.
- Consistency: what happens if the provider created the order but your system fails before registering it, or if you cancel locally and the provider does not respond.
- Idempotency: if the same create request arrives twice (double click or network retry), two orders must not be generated.
- Order states: which transitions are valid, for example what happens if you try to cancel an order already paid.
- Money: use an appropriate type for amounts and define a rounding rule.

You do not have to solve everything. They expect you to explain your decisions in `DECISIONS.md`.

## What is not expected

No database is expected (you may use one). In memory storage is fine (List, Dictionary, or Entity Framework InMemory) for orders, available products and anything else. No authentication needed for the web app or the API (welcome if you add it).

## Evaluation criteria

- Code quality: clarity, maintainability, appropriate design patterns.
- Architecture: project structure, separation of responsibilities, layers.
- Functionality: complete and correct implementation of the requirements.
- Robustness: provider failure handling, idempotency, consistency, money handling.
- Tests: unit and integration tests covering the cases that matter.
- User interface: usability, responsive design, aesthetics.
- Code ownership and AI judgment: you can explain, defend and modify your solution in the live session, and the judgment with which you used AI.

## Delivery

Source code in a Git repository. Good version control practice is valued: meaningful commits, clear messages. The repository must include:

- `README.md`: how to bring everything up with one command (for example `docker compose up` or a script).
- Tests: unit tests on provider selection and fee calculation, including tier edges. Integration tests are a plus.
- `DECISIONS.md` (max 1 page): your assumptions, design trade-offs, and what you would do differently with more time. Write it in your own words.
- `AI_USAGE.md` (half a page): which AI tools you used, for which parts, and at least one example of something the AI proposed that you discarded or corrected, with the reason.
