import type { Order, Product, Quote } from '../api/types'

export const products: Product[] = [
  { id: 1, name: 'Laptop Lenovo', unitPrice: 2221 },
  { id: 2, name: 'Laptop Dell', unitPrice: 1200 },
  { id: 8, name: 'Cable USB-C', unitPrice: 120 },
]

export const quote = (overrides: Partial<Quote> = {}): Quote => ({
  amount: 3421,
  provider: 'PagaFacil',
  fee: 34.21,
  ranking: [
    { provider: 'PagaFacil', fee: 34.21 },
    { provider: 'CazaPagos', fee: 51.32 },
  ],
  ...overrides,
})

export function order(overrides: Partial<Order> = {}): Order {
  return {
    orderId: 1,
    status: 'Created',
    paymentMode: 'Cash',
    amount: 3421,
    provider: 'PagaFacil',
    providerOrderId: 'p-1',
    fees: [{ name: 'Sales Commision', amount: 15 }],
    taxes: [],
    products: [
      { name: 'Laptop Lenovo', unitPrice: 2221 },
      { name: 'Laptop Dell', unitPrice: 1200 },
    ],
    createdAt: '2026-12-14T21:00:00Z',
    ...overrides,
  }
}
