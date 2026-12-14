// Tipos del contrato de la API (Payments.Api). Los nombres siguen el JSON que devuelve.

export type PaymentMode = 'Cash' | 'Card' | 'Transfer'

export type OrderStatus = 'Creating' | 'Created' | 'Paid' | 'Cancelled' | 'Failed' | 'Unknown'

export type FailureReason = 'ProviderRejected' | 'NoProviderReached' | 'NotFoundAtProvider'

export interface Product {
  id: number
  name: string
  unitPrice: number
}

export interface MoneyLine {
  name: string
  amount: number
}

export interface Order {
  orderId: number
  status: OrderStatus
  paymentMode: PaymentMode
  amount: number
  provider: string
  providerOrderId?: string
  fees: MoneyLine[]
  taxes: MoneyLine[]
  products: { name: string; unitPrice: number }[]
  createdAt: string
  failureReason?: FailureReason
  // Solo en el detalle: true si el proveedor no respondió y el dato es el local sin verificar.
  stale?: boolean
}

/** Vista previa del create: el proveedor más barato según las reglas locales y el ranking completo. */
export interface Quote {
  amount: number
  provider: string
  fee: number
  ranking: { provider: string; fee: number }[]
}

export interface CreateOrderBody {
  paymentMode: PaymentMode
  products: { name: string; unitPrice: number }[]
}
