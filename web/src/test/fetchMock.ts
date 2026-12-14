import { vi } from 'vitest'

export interface SentRequest {
  url: string
  method: string
  headers: Record<string, string>
  body: unknown
}

type Handler = (request: SentRequest) => Response | Promise<Response>

/** Reemplaza fetch y graba cada request. El handler decide la respuesta. */
export function mockFetch(handler: Handler): SentRequest[] {
  const sent: SentRequest[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
      const request: SentRequest = {
        url: String(input),
        method: (init.method ?? 'GET').toUpperCase(),
        headers: Object.fromEntries(new Headers(init.headers).entries()),
        body: typeof init.body === 'string' ? JSON.parse(init.body) : undefined,
      }
      sent.push(request)
      return handler(request)
    }),
  )
  return sent
}

export const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })

export const problem = (status: number, extra: Record<string, unknown> = {}) =>
  new Response(JSON.stringify({ title: 'Problem', status, ...extra }), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  })

export const networkError = () => Promise.reject(new TypeError('Failed to fetch'))

/** Promesa que el test resuelve cuando quiere, para observar estados intermedios. */
export function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>((r) => (resolve = r))
  return { promise, resolve }
}
