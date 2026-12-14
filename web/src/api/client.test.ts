import { describe, expect, it } from 'vitest'
import { mockFetch, json, networkError, problem } from '../test/fetchMock'
import { order } from '../test/data'
import { ApiError, api } from './client'

describe('api client', () => {
  it('creates an order with the idempotency key and a JSON body', async () => {
    const sent = mockFetch(() => json(order(), 201))

    const created = await api.createOrder({ paymentMode: 'Cash', products: [{ name: 'A', unitPrice: 10 }] }, 'key-1')

    expect(created.orderId).toBe(1)
    expect(sent[0].url).toBe('/api/orders')
    expect(sent[0].method).toBe('POST')
    expect(sent[0].headers['idempotency-key']).toBe('key-1')
    expect(sent[0].body).toEqual({ paymentMode: 'Cash', products: [{ name: 'A', unitPrice: 10 }] })
  })

  it('turns problem details into an ApiError with the order id', async () => {
    mockFetch(() => problem(503, { orderId: 7, failureReason: 'NoProviderReached' }))

    const error = await api.createOrder({ paymentMode: 'Card', products: [] }, 'k').catch((e) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(503)
    expect(error.orderId).toBe(7)
  })

  it('turns a network failure into an ApiError with status 0', async () => {
    mockFetch(networkError)

    const error = await api.listOrders().catch((e) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(0)
  })

  it('posts pay and cancel to the order routes', async () => {
    const sent = mockFetch(() => json(order({ status: 'Paid' })))

    await api.payOrder(1)
    await api.cancelOrder(2)

    expect(sent.map((r) => `${r.method} ${r.url}`)).toEqual(['POST /api/orders/1/pay', 'POST /api/orders/2/cancel'])
  })
})
