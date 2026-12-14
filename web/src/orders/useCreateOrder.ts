import { useCallback, useRef, useState } from 'react'
import { ApiError, api } from '../api/client'
import type { CreateOrderBody, Order } from '../api/types'

export type CreateOutcome = { order: Order } | { error: ApiError }

/**
 * Crea órdenes con una Idempotency-Key por payload: la misma orden intentada otra vez (por ejemplo
 * después de un error de red) reusa la key, así el servidor no la crea dos veces. La key se descarta
 * cuando el servidor ya tiene una orden para ella (éxito, o un 502/503 con orderId), y cambia si
 * el usuario cambia la orden.
 */
export function useCreateOrder() {
  const pending = useRef<{ key: string; payload: string } | null>(null)
  // El ref corta un doble click antes de que React re-renderice el botón deshabilitado.
  const inFlight = useRef(false)
  const [sending, setSending] = useState(false)

  const submit = useCallback(async (body: CreateOrderBody): Promise<CreateOutcome | null> => {
    if (inFlight.current) {
      return null
    }

    const payload = JSON.stringify(body)
    if (pending.current?.payload !== payload) {
      pending.current = { key: crypto.randomUUID(), payload }
    }

    inFlight.current = true
    setSending(true)
    try {
      const order = await api.createOrder(body, pending.current.key)
      pending.current = null
      return { order }
    } catch (e) {
      const error = e instanceof ApiError ? e : new ApiError(-1, String(e))
      if (error.orderId !== undefined) {
        pending.current = null
      }
      return { error }
    } finally {
      inFlight.current = false
      setSending(false)
    }
  }, [])

  return { submit, sending }
}
