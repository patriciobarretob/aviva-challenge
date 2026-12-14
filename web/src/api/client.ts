import type { CreateOrderBody, Order, Product, Quote } from './types'

/**
 * Error de la API. status 0 significa que no hubo respuesta (sin red o servidor caído).
 * orderId viene en los 502/503 de un create: la orden quedó registrada como fallida.
 */
export class ApiError extends Error {
  readonly status: number
  readonly orderId?: number

  constructor(status: number, title: string, orderId?: number) {
    super(title)
    this.name = 'ApiError'
    this.status = status
    this.orderId = orderId
  }
}

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response
  try {
    response = await fetch(path, init)
  } catch {
    throw new ApiError(0, 'Network error')
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  return (await response.json()) as T
}

// Lee un ProblemDetails si lo hay; si el body no es JSON, alcanza con el código.
async function toApiError(response: Response): Promise<ApiError> {
  const body = (await response.json().catch(() => ({}))) as { title?: string; orderId?: number }
  return new ApiError(response.status, body.title ?? response.statusText, body.orderId)
}

const POST: RequestInit = { method: 'POST' }

export const api = {
  getProducts: () => request<Product[]>('/api/products'),

  listOrders: () => request<Order[]>('/api/orders'),

  getOrder: (id: number) => request<Order>(`/api/orders/${id}`),

  createOrder: (body: CreateOrderBody, idempotencyKey: string) =>
    request<Order>('/api/orders', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', 'Idempotency-Key': idempotencyKey },
      body: JSON.stringify(body),
    }),

  quoteOrder: (body: CreateOrderBody, signal?: AbortSignal) =>
    request<Quote>('/api/orders/quote', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
      signal,
    }),

  payOrder: (id: number) => request<Order>(`/api/orders/${id}/pay`, POST),

  cancelOrder: (id: number) => request<Order>(`/api/orders/${id}/cancel`, POST),
}
