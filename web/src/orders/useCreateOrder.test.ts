import { act, renderHook } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { deferred, json, mockFetch } from '../test/fetchMock'
import { order } from '../test/data'
import { useCreateOrder } from './useCreateOrder'

const body = { paymentMode: 'Cash' as const, products: [{ name: 'A', unitPrice: 10 }] }

describe('useCreateOrder', () => {
  it('ignores a second submit while the first is in flight, even before a re-render', async () => {
    const response = deferred<Response>()
    const sent = mockFetch(() => response.promise)
    const { result } = renderHook(() => useCreateOrder())

    let first: Promise<unknown> = Promise.resolve()
    let second: unknown
    await act(async () => {
      // Las dos llamadas en el mismo tick: el botón todavía no se deshabilitó.
      first = result.current.submit(body)
      second = await result.current.submit(body)
    })

    expect(second).toBeNull()
    response.resolve(json(order(), 201))
    await act(() => first)
    expect(sent).toHaveLength(1)
  })
})
