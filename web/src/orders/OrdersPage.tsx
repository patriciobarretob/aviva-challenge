import { Alert, Badge, Button, Group, Paper, Table, Text, Title } from '@mantine/core'
import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { Order } from '../api/types'
import { loadMessage, messageFor } from '../errors'
import { dateTime, modeLabel, money, statusColor, statusLabel } from '../labels'
import { OrderDetailModal } from './OrderDetailModal'

type Action = 'pay' | 'cancel'

/** Pantalla 2: grid de órdenes con pagar, cancelar, detalle y nueva orden. */
export function OrdersPage() {
  const [orders, setOrders] = useState<Order[]>([])
  const [loading, setLoading] = useState(true)
  // Un error al cargar la lista y uno de pagar o cancelar se explican distinto.
  const [error, setError] = useState<{ cause: unknown; loading: boolean } | null>(null)
  const [busyId, setBusyId] = useState<number | null>(null)
  const [detailId, setDetailId] = useState<number | null>(null)

  const replace = useCallback((updated: Order) => {
    setOrders((current) => current.map((o) => (o.orderId === updated.orderId ? updated : o)))
  }, [])

  // La lista sale del almacenamiento local de la API: no consulta a los proveedores.
  const fetchOrders = useCallback(
    () =>
      api
        .listOrders()
        .then((list) => {
          setOrders(list)
          setError(null)
        }, (cause) => setError({ cause, loading: true }))
        .finally(() => setLoading(false)),
    [],
  )

  useEffect(() => {
    void fetchOrders()
  }, [fetchOrders])

  function refresh() {
    setLoading(true)
    void fetchOrders()
  }

  // Pagar y cancelar: la fila cambia solo con la respuesta de la API (que esperó al proveedor).
  async function run(order: Order, action: Action) {
    setBusyId(order.orderId)
    setError(null)
    try {
      replace(action === 'pay' ? await api.payOrder(order.orderId) : await api.cancelOrder(order.orderId))
    } catch (cause) {
      setError({ cause, loading: false })
    } finally {
      setBusyId(null)
    }
  }

  return (
    <>
      <Group justify="space-between" mb="md">
        <Title order={2}>Órdenes</Title>
        <Group gap="xs">
          <Button variant="default" onClick={refresh} loading={loading}>
            Actualizar
          </Button>
          <Button component={Link} to="/">
            Nueva orden
          </Button>
        </Group>
      </Group>

      {error !== null && (
        <Alert color="red" mb="md">
          {error.loading ? loadMessage(error.cause, 'la lista de órdenes') : messageFor(error.cause)}
        </Alert>
      )}

      <Paper withBorder>
        <Table.ScrollContainer minWidth={820}>
          <Table highlightOnHover verticalSpacing="xs">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Orden</Table.Th>
                <Table.Th>Fecha</Table.Th>
                <Table.Th>Estado</Table.Th>
                <Table.Th>Método</Table.Th>
                <Table.Th>Proveedor</Table.Th>
                <Table.Th ta="right">Monto</Table.Th>
                <Table.Th ta="right">Comisión</Table.Th>
                <Table.Th />
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {orders.map((o) => (
                <Table.Tr key={o.orderId}>
                  <Table.Td>#{o.orderId}</Table.Td>
                  <Table.Td>{dateTime(o.createdAt)}</Table.Td>
                  <Table.Td>
                    <Badge color={statusColor[o.status]}>{statusLabel[o.status]}</Badge>
                  </Table.Td>
                  <Table.Td>{modeLabel[o.paymentMode]}</Table.Td>
                  <Table.Td>{o.provider}</Table.Td>
                  <Table.Td ta="right">{money(o.amount)}</Table.Td>
                  <Table.Td ta="right">{money(o.fees.reduce((sum, f) => sum + f.amount, 0))}</Table.Td>
                  <Table.Td>
                    <Group gap="xs" justify="flex-end" wrap="nowrap">
                      <Button size="xs" variant="default" onClick={() => setDetailId(o.orderId)}>
                        Detalle
                      </Button>
                      {o.status === 'Created' && (
                        <>
                          <Button size="xs" color="green" disabled={busyId !== null} loading={busyId === o.orderId} onClick={() => void run(o, 'pay')}>
                            Pagar
                          </Button>
                          <Button size="xs" color="red" variant="light" disabled={busyId !== null} onClick={() => void run(o, 'cancel')}>
                            Cancelar
                          </Button>
                        </>
                      )}
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
        {!loading && orders.length === 0 && (
          <Text c="dimmed" ta="center" p="md">
            Todavía no hay órdenes.
          </Text>
        )}
      </Paper>

      <OrderDetailModal orderId={detailId} onClose={() => setDetailId(null)} onLoaded={replace} />
    </>
  )
}
