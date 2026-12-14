import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Order } from '../api/types'
import { json, mockFetch, problem, type SentRequest } from '../test/fetchMock'
import { order } from '../test/data'
import { renderPage } from '../test/render'
import { OrdersPage } from './OrdersPage'

function setup(orders: Order[], respond: (request: SentRequest) => Response | undefined = () => undefined) {
  const sent = mockFetch((request) => respond(request) ?? json(request.url === '/api/orders' ? orders : orders[0]))
  renderPage(<OrdersPage />, '/orders')
  return sent
}

const row = async (id: number) => (await screen.findByText(`#${id}`)).closest('tr')!

describe('OrdersPage', () => {
  it('shows each order with its status, method, provider and amounts', async () => {
    setup([order({ orderId: 3, status: 'Paid', paymentMode: 'Card', provider: 'CazaPagos', amount: 6000, fees: [{ name: 'Fee', amount: 30 }] })])

    const r = within(await row(3))
    expect(r.getByText('Pagada')).toBeInTheDocument()
    expect(r.getByText('Tarjeta')).toBeInTheDocument()
    expect(r.getByText('CazaPagos')).toBeInTheDocument()
    expect(r.getByText('$6,000.00')).toBeInTheDocument()
    expect(r.getByText('$30.00')).toBeInTheDocument()
  })

  it('offers pay and cancel only for created orders', async () => {
    setup([
      order({ orderId: 1, status: 'Created' }),
      order({ orderId: 2, status: 'Paid' }),
      order({ orderId: 3, status: 'Cancelled' }),
      order({ orderId: 4, status: 'Failed' }),
      order({ orderId: 5, status: 'Unknown' }),
    ])

    const created = within(await row(1))
    expect(created.getByRole('button', { name: 'Pagar' })).toBeInTheDocument()
    expect(created.getByRole('button', { name: 'Cancelar' })).toBeInTheDocument()
    for (const id of [2, 3, 4, 5]) {
      const other = within(await row(id))
      expect(other.queryByRole('button', { name: 'Pagar' })).not.toBeInTheDocument()
      expect(other.queryByRole('button', { name: 'Cancelar' })).not.toBeInTheDocument()
      expect(other.getByRole('button', { name: 'Detalle' })).toBeInTheDocument()
    }
  })

  it('updates the row after paying', async () => {
    const user = userEvent.setup()
    const sent = setup([order({ orderId: 1 })], (r) => (r.url.endsWith('/pay') ? json(order({ orderId: 1, status: 'Paid' })) : undefined))

    await user.click(within(await row(1)).getByRole('button', { name: 'Pagar' }))

    expect(await within(await row(1)).findByText('Pagada')).toBeInTheDocument()
    expect(sent.some((r) => r.method === 'POST' && r.url === '/api/orders/1/pay')).toBe(true)
  })

  it.each([
    [409, /La orden ya no permite esta acción/],
    [503, /El proveedor no está disponible/],
  ])('shows a clear message when cancel returns %i and keeps the row', async (status, message) => {
    const user = userEvent.setup()
    setup([order({ orderId: 1 })], (r) => (r.url.endsWith('/cancel') ? problem(status) : undefined))

    await user.click(within(await row(1)).getByRole('button', { name: 'Cancelar' }))
    await user.click(await screen.findByRole('button', { name: 'Sí, cancelar' }))

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(within(await row(1)).getByText('Creada')).toBeInTheDocument()
  })

  it('asks for confirmation before cancelling', async () => {
    const user = userEvent.setup()
    const sent = setup([order({ orderId: 1 })], (r) => (r.url.endsWith('/cancel') ? json(order({ orderId: 1, status: 'Cancelled' })) : undefined))
    const cancels = () => sent.filter((r) => r.url.endsWith('/cancel'))

    await user.click(within(await row(1)).getByRole('button', { name: 'Cancelar' }))
    expect(await screen.findByText(/¿Cancelar la orden #1\?/)).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Volver' }))
    expect(cancels()).toHaveLength(0)

    await user.click(within(await row(1)).getByRole('button', { name: 'Cancelar' }))
    await user.click(await screen.findByRole('button', { name: 'Sí, cancelar' }))
    expect(await within(await row(1)).findByText('Cancelada')).toBeInTheDocument()
    expect(cancels()).toHaveLength(1)
  })

  it('filters by status from the summary', async () => {
    const user = userEvent.setup()
    setup([order({ orderId: 1, status: 'Created' }), order({ orderId: 2, status: 'Paid' })])

    await user.click(await screen.findByRole('button', { name: /Pagadas 1/ }))

    expect(screen.queryByText('#1')).not.toBeInTheDocument()
    expect(screen.getByText('#2')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /Todas 2/ }))
    expect(screen.getByText('#1')).toBeInTheDocument()
  })

  it('searches by order number', async () => {
    const user = userEvent.setup()
    setup([order({ orderId: 1 }), order({ orderId: 2 })])

    await user.type(await screen.findByRole('textbox', { name: 'Buscar orden' }), '2')

    expect(screen.queryByText('#1')).not.toBeInTheDocument()
    expect(screen.getByText('#2')).toBeInTheDocument()
  })

  it('says the list could not be loaded without blaming a provider', async () => {
    mockFetch(() => problem(502))
    renderPage(<OrdersPage />, '/orders')

    expect(await screen.findByText(/No se pudo cargar la lista de órdenes/)).toBeInTheDocument()
    expect(screen.queryByText(/proveedor/)).not.toBeInTheDocument()
  })

  it('has a link to create a new order', async () => {
    setup([])

    expect(await screen.findByRole('link', { name: 'Nueva orden' })).toHaveAttribute('href', '/')
  })

  it('opens the detail with fees, taxes and products', async () => {
    const user = userEvent.setup()
    const detail = order({
      orderId: 7,
      provider: 'CazaPagos',
      providerOrderId: 'qVFCjU7U1p',
      fees: [{ name: 'Sales Commision', amount: 17.5 }],
      taxes: [{ name: 'IVA', amount: 107.63 }],
      stale: false,
    })
    setup([order({ orderId: 7 })], (r) => (r.url === '/api/orders/7' ? json(detail) : undefined))

    await user.click(within(await row(7)).getByRole('button', { name: 'Detalle' }))

    const dialog = within(await screen.findByRole('dialog'))
    expect(await dialog.findByText('qVFCjU7U1p')).toBeInTheDocument()
    expect(dialog.getByText('IVA')).toBeInTheDocument()
    expect(dialog.getByText('$107.63')).toBeInTheDocument()
    expect(dialog.getByText('$17.50')).toBeInTheDocument()
    expect(dialog.getByText('Laptop Lenovo')).toBeInTheDocument()
    expect(dialog.queryByText(/no está verificado/)).not.toBeInTheDocument()
  })

  it('warns when the detail could not be verified with the provider', async () => {
    const user = userEvent.setup()
    setup([order({ orderId: 7 })], (r) => (r.url === '/api/orders/7' ? json(order({ orderId: 7, stale: true })) : undefined))

    await user.click(within(await row(7)).getByRole('button', { name: 'Detalle' }))

    expect(await within(await screen.findByRole('dialog')).findByText(/no está verificado/)).toBeInTheDocument()
  })

  it('shows why a failed order failed', async () => {
    const user = userEvent.setup()
    const failed = order({ orderId: 8, status: 'Failed', failureReason: 'NoProviderReached', providerOrderId: undefined })
    setup([failed], (r) => (r.url === '/api/orders/8' ? json(failed) : undefined))

    await user.click(within(await row(8)).getByRole('button', { name: 'Detalle' }))

    expect(await within(await screen.findByRole('dialog')).findByText(/No se pudo contactar a ningún proveedor/)).toBeInTheDocument()
  })

  it('refreshes the row with what the detail returned', async () => {
    const user = userEvent.setup()
    setup([order({ orderId: 5, status: 'Unknown' })], (r) =>
      r.url === '/api/orders/5' ? json(order({ orderId: 5, status: 'Created' })) : undefined,
    )

    await user.click(within(await row(5)).getByRole('button', { name: 'Detalle' }))
    await screen.findByRole('dialog')

    await waitFor(() => expect(within(screen.getByText('#5').closest('tr')!).getByText('Creada')).toBeInTheDocument())
  })
})
