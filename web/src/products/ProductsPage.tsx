import { Alert, Anchor, Button, Checkbox, Group, Paper, Radio, Stack, Table, Text, Title } from '@mantine/core'
import { type ReactElement, useEffect, useMemo, useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { PaymentMode, Product } from '../api/types'
import { loadMessage, messageFor } from '../errors'
import { modeLabel, money } from '../labels'
import { type CreateOutcome, useCreateOrder } from '../orders/useCreateOrder'

const modes: PaymentMode[] = ['Cash', 'Card', 'Transfer']

/** Pantalla 1: catálogo de productos y creación de órdenes. */
export function ProductsPage() {
  const [products, setProducts] = useState<Product[]>([])
  const [loadError, setLoadError] = useState<unknown>(null)
  const [selected, setSelected] = useState<Set<number>>(new Set())
  const [mode, setMode] = useState<PaymentMode | null>(null)
  const [outcome, setOutcome] = useState<CreateOutcome | null>(null)
  const { submit, sending } = useCreateOrder()

  useEffect(() => {
    api.getProducts().then(setProducts, setLoadError)
  }, [])

  // En el orden del catálogo, no en el orden en que se marcaron.
  const chosen = useMemo(() => products.filter((p) => selected.has(p.id)), [products, selected])
  const total = chosen.reduce((sum, p) => sum + p.unitPrice, 0)

  function toggle(id: number) {
    setSelected((current) => {
      const next = new Set(current)
      if (!next.delete(id)) {
        next.add(id)
      }
      return next
    })
  }

  async function create() {
    if (!mode) {
      return
    }
    const result = await submit({
      paymentMode: mode,
      products: chosen.map((p) => ({ name: p.name, unitPrice: p.unitPrice })),
    })
    if (result) {
      setOutcome(result)
    }
  }

  return (
    <Stack>
      <Title order={2}>Productos</Title>
      {loadError !== null && <Alert color="red">{loadMessage(loadError, 'el catálogo')}</Alert>}

      <Paper withBorder>
        <Table highlightOnHover>
          <Table.Thead>
            <Table.Tr>
              <Table.Th w={40} />
              <Table.Th>Producto</Table.Th>
              <Table.Th ta="right">Precio</Table.Th>
            </Table.Tr>
          </Table.Thead>
          <Table.Tbody>
            {products.map((p) => (
              <Table.Tr key={p.id}>
                <Table.Td>
                  <Checkbox aria-label={p.name} checked={selected.has(p.id)} onChange={() => toggle(p.id)} />
                </Table.Td>
                <Table.Td>{p.name}</Table.Td>
                <Table.Td ta="right">{money(p.unitPrice)}</Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      </Paper>

      <Radio.Group label="Método de pago" value={mode} onChange={(value) => setMode(value as PaymentMode)}>
        <Group mt="xs">
          {modes.map((m) => (
            <Radio key={m} value={m} label={modeLabel[m]} />
          ))}
        </Group>
      </Radio.Group>

      <Group justify="space-between">
        <Text fw={600}>Total: {money(total)}</Text>
        <Button onClick={create} loading={sending} disabled={chosen.length === 0 || mode === null || sending}>
          Crear orden
        </Button>
      </Group>

      {outcome && <OutcomeMessage outcome={outcome} />}
    </Stack>
  )
}

function OutcomeMessage({ outcome }: { outcome: CreateOutcome }): ReactElement {
  if ('error' in outcome) {
    const { error } = outcome
    return (
      <Alert color="red">
        {messageFor(error)}
        {error.orderId !== undefined && ` Quedó registrada como orden #${error.orderId} (fallida).`}
      </Alert>
    )
  }

  const { order } = outcome
  const link = (
    <Anchor component={Link} to="/orders">
      Ver órdenes
    </Anchor>
  )

  // Un reintento con la misma key devuelve la orden con su estado actual, no una foto del create.
  // El switch cubre todos los estados y el retorno es ReactElement (no undefined): un estado
  // nuevo no compila hasta decidir su mensaje.
  switch (order.status) {
    case 'Created': {
      const fee = order.fees.reduce((sum, f) => sum + f.amount, 0)
      return (
        <Alert color="green">
          Orden #{order.orderId} creada con {order.provider}. Comisión: {money(fee)}. {link}
        </Alert>
      )
    }
    case 'Creating':
    case 'Unknown':
      // 202: el proveedor no respondió a tiempo. El detalle la reconcilia.
      return (
        <Alert color="yellow">
          Orden #{order.orderId} registrada, pero el proveedor no confirmó a tiempo. Revisa su detalle en unos
          momentos. {link}
        </Alert>
      )
    case 'Paid':
    case 'Cancelled':
      return (
        <Alert color="blue">
          La orden #{order.orderId} ya estaba registrada y está {order.status === 'Paid' ? 'pagada' : 'cancelada'}. No
          se creó una orden nueva. {link}
        </Alert>
      )
    case 'Failed':
      // La API responde 502/503 para una orden fallida; se cubre por si llega con 2xx.
      return (
        <Alert color="red">
          La orden #{order.orderId} quedó registrada como fallida. {link}
        </Alert>
      )
  }
}
