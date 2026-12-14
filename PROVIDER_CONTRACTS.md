# Provider contracts (read from each swagger.json on 2026-12-14)

Auth for both: header `x-api-key`. Both: no 4xx/5xx documented in the spec (only 200).

## PagaFacil  (https://app-paga-chg-aviva.azurewebsites.net)
- GET  /Order            -> 200 [OrderModel]
- POST /Order            body OrderCreateModel -> 200 OrderEntity
- GET  /Order/{id}       (id: string path) -> 200 OrderModel
- PUT  /cancel?id=       (id: query string) -> 200, no body
- PUT  /pay?id=          (id: query string) -> 200, no body

Schemas
- OrderCreateModel: method (OrderPaymentMethod), products [OrderProduct]?
- OrderEntity: orderId (uuid), amount (double), status, method, fees [OrderFee]?, products?, createdDate, createdBy?
- OrderModel:  orderId (uuid), amount, status, method, fees?, products?
- OrderFee: name?, amount
- OrderProduct: name?, unitPrice
- OrderPaymentMethod: None | Cash | Card | Transfer
- OrderStatus: None | Pending | Paid | Cancelled

## CazaPagos  (https://app-caza-chg-aviva.azurewebsites.net)
- GET  /Order            -> 200 [OrderModel]
- POST /Order            body OrderCreateModel -> 200 OrderEntity
- GET  /Order/{id}       -> 200 OrderModel
- POST /Order/Quote      body OrderCreateModel -> 200 OrderQuote   (extra: provider computes fees/taxes)
- PUT  /cancellation?id= -> 200, no body
- PUT  /payment?id=      -> 200, no body

Schemas
- OrderCreateModel: method, products?
- OrderEntity: orderId (string?), amount, status, method, fees [OrderFee]?, taxes [OrderTax]?, products?, createdDate, createdBy?
- OrderModel:  orderId (string?), amount, status, method, fees?, taxes?, products?
- OrderFee: title?, amount            (PagaFacil uses `name`)
- OrderTax: tax?, amount
- OrderQuote: fees?, taxes?, orderTotal
- OrderProduct: name?, unitPrice
- OrderPaymentMethod: None | CreditCard | Transfer     (PagaFacil uses `Card`, and has Cash)
- OrderStatus: None | Pending | Paid | Cancelled

## Differences the adapters must absorb
- Payment method enum: Card (PagaFacil) vs CreditCard (CazaPagos). Cash only PagaFacil, Transfer only CazaPagos.
- Fee label field: name vs title.
- orderId: uuid vs free string.
- Cancel/pay routes: /cancel,/pay vs /cancellation,/payment. Both take `id` as query string, return empty 200.
- CazaPagos has taxes and a Quote endpoint; PagaFacil does not.
- No idempotency key or external-reference field in either create payload.
- Provider order status starts at Pending (no "Created").
