import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { CreateOrderBody, Quote } from '../api/types'

export type QuoteState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'ready'; quote: Quote }
  | { status: 'error'; error: unknown }

type Result = { key: string; quote: Quote } | { key: string; error: unknown }

// Espera a que el usuario deje de cambiar la selección antes de pedir la cotización.
const DEBOUNCE_MS = 250

/**
 * Vista previa del proveedor y la comisión para lo que el usuario eligió. No crea nada.
 * body null significa que la selección está incompleta (sin productos o sin método).
 */
export function useQuote(body: CreateOrderBody | null): QuoteState {
  const key = body === null ? null : JSON.stringify(body)
  const [result, setResult] = useState<Result | null>(null)

  useEffect(() => {
    if (key === null) {
      return
    }
    const abort = new AbortController()
    const timer = setTimeout(() => {
      api.quoteOrder(JSON.parse(key) as CreateOrderBody, abort.signal).then(
        (quote) => setResult({ key, quote }),
        (error) => !abort.signal.aborted && setResult({ key, error }),
      )
    }, DEBOUNCE_MS)
    return () => {
      clearTimeout(timer)
      abort.abort()
    }
  }, [key])

  // Un resultado de otra selección no vale: se muestra "cargando" hasta que llegue el de esta.
  if (key === null) {
    return { status: 'idle' }
  }
  if (result === null || result.key !== key) {
    return { status: 'loading' }
  }
  return 'quote' in result ? { status: 'ready', quote: result.quote } : { status: 'error', error: result.error }
}
