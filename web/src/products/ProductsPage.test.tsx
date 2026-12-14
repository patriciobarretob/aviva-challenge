import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { deferred, json, mockFetch, networkError, problem, type SentRequest } from '../test/fetchMock'
import { order, products, quote } from '../test/data'
import { renderPage } from '../test/render'
import { ProductsPage } from './ProductsPage'

type Responder = (request: SentRequest) => Response | Promise<Response>

/** Catálogo fijo; la cotización y las creaciones responden lo que diga cada test. */
function setup(createResponse: Responder, quoteResponse: Responder = () => json(quote())) {
  const sent = mockFetch((request) => {
    if (request.method === 'GET') return json(products)
    if (request.url === '/api/orders/quote') return quoteResponse(request)
    return createResponse(request)
  })
  renderPage(<ProductsPage />)
  const creates = () => sent.filter((r) => r.method === 'POST' && r.url === '/api/orders')
  const quotes = () => sent.filter((r) => r.url === '/api/orders/quote')
  return { creates, quotes }
}

async function choose(user: ReturnType<typeof userEvent.setup>, productNames: string[], method?: string) {
  for (const name of productNames) {
    await user.click(await screen.findByRole('checkbox', { name }))
  }
  if (method) {
    await user.click(screen.getByRole('radio', { name: method }))
  }
}

const createButton = () => screen.getByRole('button', { name: 'Crear orden' })

describe('ProductsPage', () => {
  it('lists the catalog', async () => {
    setup(() => json(order(), 201))

    expect(await screen.findByText('Laptop Lenovo')).toBeInTheDocument()
    expect(screen.getByText('Cable USB-C')).toBeInTheDocument()
  })

  it('says the catalog could not be loaded without blaming a provider', async () => {
    mockFetch(() => problem(502))
    renderPage(<ProductsPage />)

    expect(await screen.findByText(/No se pudo cargar el catálogo/)).toBeInTheDocument()
    expect(screen.queryByText(/proveedor/)).not.toBeInTheDocument()
  })

  it('needs at least one product and a payment method', async () => {
    const user = userEvent.setup()
    setup(() => json(order(), 201))

    await screen.findByText('Laptop Lenovo')
    expect(createButton()).toBeDisabled()

    await choose(user, ['Laptop Lenovo'])
    expect(createButton()).toBeDisabled()

    await choose(user, [], 'Efectivo')
    expect(createButton()).toBeEnabled()
  })

  it('shows the total of the selected products', async () => {
    const user = userEvent.setup()
    setup(() => json(order(), 201))

    await choose(user, ['Laptop Lenovo', 'Laptop Dell'])

    expect(screen.getByText(/Total: \$3,421\.00/)).toBeInTheDocument()
  })

  it('sends the selected products and shows the created order', async () => {
    const user = userEvent.setup()
    const { creates } = setup(() => json(order({ orderId: 12 }), 201))

    await choose(user, ['Laptop Lenovo', 'Laptop Dell'], 'Efectivo')
    await user.click(createButton())

    expect(await screen.findByText(/Orden #12 creada con PagaFacil/)).toBeInTheDocument()
    expect(creates()[0].body).toEqual({
      paymentMode: 'Cash',
      products: [
        { name: 'Laptop Lenovo', unitPrice: 2221 },
        { name: 'Laptop Dell', unitPrice: 1200 },
      ],
    })
  })

  it('explains an order whose outcome is not confirmed yet', async () => {
    const user = userEvent.setup()
    setup(() => json(order({ orderId: 5, status: 'Unknown' }), 202))

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())

    expect(await screen.findByText(/Orden #5 registrada, pero el proveedor no confirmó/)).toBeInTheDocument()
  })

  // Un reintento con la misma key devuelve la orden con su estado actual, que pudo cambiar
  // (por ejemplo, la respuesta original se perdió y la orden se pagó desde el grid).
  it.each([
    ['Created', /Orden #4 creada con PagaFacil/],
    ['Unknown', /Orden #4 registrada, pero el proveedor no confirmó a tiempo/],
    ['Creating', /Orden #4 registrada, pero el proveedor no confirmó a tiempo/],
    ['Paid', /La orden #4 ya estaba registrada y está pagada/],
    ['Cancelled', /La orden #4 ya estaba registrada y está cancelada/],
  ] as const)('shows a message for a %s order', async (status, message) => {
    const user = userEvent.setup()
    setup(() => json(order({ orderId: 4, status }), status === 'Created' || status === 'Paid' || status === 'Cancelled' ? 201 : 202))

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Ver órdenes' })).toHaveAttribute('href', '/orders')
  })

  it('previews the provider and the fee before creating', async () => {
    const user = userEvent.setup()
    const { quotes } = setup(() => json(order(), 201))

    await choose(user, ['Laptop Lenovo', 'Laptop Dell'], 'Tarjeta')

    expect(await screen.findByText(/Se cobrará con PagaFacil/)).toBeInTheDocument()
    expect(screen.getByText(/Comisión estimada: \$34\.21/)).toBeInTheDocument()
    expect(screen.getByText(/CazaPagos: \$51\.32/)).toBeInTheDocument()
    expect(quotes().at(-1)!.body).toEqual({
      paymentMode: 'Card',
      products: [
        { name: 'Laptop Lenovo', unitPrice: 2221 },
        { name: 'Laptop Dell', unitPrice: 1200 },
      ],
    })
  })

  it('does not ask for a quote until there are products and a method', async () => {
    const user = userEvent.setup()
    const { quotes } = setup(() => json(order(), 201))

    await choose(user, ['Laptop Lenovo'])
    await new Promise((r) => setTimeout(r, 400))

    expect(quotes()).toHaveLength(0)
  })

  it('explains and blocks the order when no provider accepts the method', async () => {
    const user = userEvent.setup()
    setup(() => json(order(), 201), () => problem(422))

    await choose(user, ['Cable USB-C'], 'Transferencia')

    expect(await screen.findByText(/Ningún proveedor acepta ese método de pago/)).toBeInTheDocument()
    expect(createButton()).toBeDisabled()
  })

  it('removes a product from the summary', async () => {
    const user = userEvent.setup()
    setup(() => json(order(), 201))

    await choose(user, ['Laptop Lenovo', 'Laptop Dell'])
    await user.click(screen.getByRole('button', { name: 'Quitar Laptop Dell' }))

    expect(screen.getByText(/Total: \$2,221\.00/)).toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'Laptop Dell' })).not.toBeChecked()
  })

  // Cuando el servidor ya tiene una orden (201 o 202), la selección se limpia; el método queda.
  it.each([
    ['created', 201, 'Created'],
    ['not confirmed yet', 202, 'Unknown'],
  ] as const)('clears the products after an order is %s', async (_, code, status) => {
    const user = userEvent.setup()
    setup(() => json(order({ status }), code))

    await choose(user, ['Laptop Lenovo', 'Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    await screen.findByRole('link', { name: 'Ver órdenes' })

    expect(screen.getByRole('checkbox', { name: 'Laptop Lenovo' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'Cable USB-C' })).not.toBeChecked()
    expect(screen.getByText(/Total: \$0\.00/)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Efectivo' })).toBeChecked()
    expect(createButton()).toBeDisabled()
  })

  // Sin orden en el servidor (o con una fallida), el usuario reintenta la misma compra.
  it.each([
    ['a network error', () => networkError()],
    ['a failed order', () => problem(503, { orderId: 9, failureReason: 'NoProviderReached' })],
  ] as const)('keeps the products after %s', async (_, respond) => {
    const user = userEvent.setup()
    setup(respond)

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    await screen.findByRole('alert')

    expect(screen.getByRole('checkbox', { name: 'Cable USB-C' })).toBeChecked()
    expect(createButton()).toBeEnabled()
  })

  it('hides the result when the next order starts', async () => {
    const user = userEvent.setup()
    setup(() => json(order(), 201))

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    await screen.findByText(/creada con/)
    await choose(user, ['Laptop Dell'])

    expect(screen.queryByText(/creada con/)).not.toBeInTheDocument()
  })

  it('disables the button while sending, so a double click sends one request', async () => {
    const user = userEvent.setup()
    const response = deferred<Response>()
    const { creates } = setup(() => response.promise)

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.dblClick(createButton())

    expect(createButton()).toBeDisabled()
    response.resolve(json(order(), 201))
    await screen.findByText(/creada con/)
    expect(creates()).toHaveLength(1)
  })

  it('reuses the idempotency key when retrying after a network error', async () => {
    const user = userEvent.setup()
    let calls = 0
    const { creates } = setup(() => (++calls === 1 ? networkError() : json(order(), 201)))

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    expect(await screen.findByText(/Sin conexión con el servidor/)).toBeInTheDocument()
    await user.click(createButton())
    await screen.findByText(/creada con/)

    const [first, retry] = creates()
    expect(first.headers['idempotency-key']).toBeTruthy()
    expect(retry.headers['idempotency-key']).toBe(first.headers['idempotency-key'])
  })

  it('uses a new key for the next order after a success', async () => {
    const user = userEvent.setup()
    const { creates } = setup(() => json(order(), 201))

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    await screen.findByText(/creada con/)
    await choose(user, ['Cable USB-C'])
    await user.click(createButton())
    await waitFor(() => expect(creates()).toHaveLength(2))

    expect(creates()[1].headers['idempotency-key']).not.toBe(creates()[0].headers['idempotency-key'])
  })

  it('uses a new key when the order changes after a failed attempt', async () => {
    const user = userEvent.setup()
    const { creates } = setup(() => networkError())

    await choose(user, ['Cable USB-C'], 'Efectivo')
    await user.click(createButton())
    await screen.findByText(/Sin conexión/)
    await choose(user, ['Laptop Dell'])
    await user.click(createButton())
    await waitFor(() => expect(creates()).toHaveLength(2))

    expect(creates()[1].headers['idempotency-key']).not.toBe(creates()[0].headers['idempotency-key'])
  })

  it.each([
    [422, /Ningún proveedor acepta ese método de pago/],
    [503, /El proveedor no está disponible/],
    [502, /El proveedor rechazó la operación/],
  ])('shows a clear message for %i', async (status, message) => {
    const user = userEvent.setup()
    setup(() => problem(status, status === 422 ? {} : { orderId: 9 }))

    await choose(user, ['Cable USB-C'], 'Transferencia')
    await user.click(createButton())

    expect(await screen.findByText(message)).toBeInTheDocument()
  })

  it('tells which failed order was recorded', async () => {
    const user = userEvent.setup()
    setup(() => problem(503, { orderId: 9, failureReason: 'NoProviderReached' }))

    await choose(user, ['Cable USB-C'], 'Tarjeta')
    await user.click(createButton())

    expect(await screen.findByText(/Quedó registrada como orden #9/)).toBeInTheDocument()
  })
})
