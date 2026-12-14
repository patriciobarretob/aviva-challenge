import {
  Alert,
  Badge,
  Button,
  Group,
  Modal,
  Paper,
  SimpleGrid,
  Skeleton,
  Stack,
  Table,
  Text,
  TextInput,
  Title,
  UnstyledButton,
} from '@mantine/core'
import { IconPlus, IconRefresh, IconSearch } from '@tabler/icons-react'
import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import { api } from '../api/client'
import type { Order, OrderStatus } from '../api/types'
import { loadMessage, messageFor } from '../errors'
import { dateTime, modeLabel, money, statusColor, statusLabel } from '../labels'
import { OrderDetailDrawer } from './OrderDetailDrawer'

type Action = 'pay' | 'cancel'

// Filtros de la tira de resumen. "Sin confirmar" agrupa Creating y Unknown: para el usuario es lo mismo.
const filters: { id: string; label: string; statuses: OrderStatus[] | null }[] = [
  { id: 'all', label: 'Todas', statuses: null },
  { id: 'created', label: 'Creadas', statuses: ['Created'] },
  { id: 'paid', label: 'Pagadas', statuses: ['Paid'] },
  { id: 'cancelled', label: 'Canceladas', statuses: ['Cancelled'] },
  { id: 'unknown', label: 'Sin confirmar', statuses: ['Creating', 'Unknown'] },
  { id: 'failed', label: 'Fallidas', statuses: ['Failed'] },
]

const inFilter = (order: Order, filterId: string) => {
  const statuses = filters.find((f) => f.id === filterId)!.statuses
  return statuses === null || statuses.includes(order.status)
}

const totalFee = (order: Order) => order.fees.reduce((sum, f) => sum + f.amount, 0)

/** Pantalla 2: grid de órdenes con filtros, pagar, cancelar, detalle y nueva orden. */
export function OrdersPage() {
  const [orders, setOrders] = useState<Order[]>([])
  const [loading, setLoading] = useState(true)
  // Un error al cargar la lista y uno de pagar o cancelar se explican distinto.
  const [error, setError] = useState<{ cause: unknown; loading: boolean } | null>(null)
  const [busyId, setBusyId] = useState<number | null>(null)
  const [detailId, setDetailId] = useState<number | null>(null)
  const [confirmCancel, setConfirmCancel] = useState<Order | null>(null)
  const [filter, setFilter] = useState('all')
  const [search, setSearch] = useState('')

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

  function cancelConfirmed() {
    const order = confirmCancel!
    setConfirmCancel(null)
    void run(order, 'cancel')
  }

  const term = search.trim().replace(/^#/, '')
  const visible = orders
    .filter((o) => inFilter(o, filter))
    .filter((o) => term === '' || String(o.orderId).includes(term))
    .sort((a, b) => b.orderId - a.orderId)

  return (
    <Stack gap="lg">
      <Group justify="space-between" align="flex-end">
        <Title order={1} fz={{ base: 28, sm: 40 }} lh={1.05}>
          Órdenes
        </Title>
        <Group gap="xs">
          <Button variant="default" onClick={refresh} loading={loading} leftSection={<IconRefresh size={16} />}>
            Actualizar
          </Button>
          <Button component={Link} to="/" leftSection={<IconPlus size={16} />}>
            Nueva orden
          </Button>
        </Group>
      </Group>

      <SimpleGrid cols={{ base: 3, sm: 6 }} spacing="xs">
        {filters.map((f) => {
          const active = filter === f.id
          const count = orders.filter((o) => inFilter(o, f.id)).length
          return (
            <UnstyledButton
              key={f.id}
              onClick={() => setFilter(f.id)}
              aria-pressed={active}
              aria-label={`${f.label} ${count}`}
              p="sm"
              bg={active ? 'var(--mantine-primary-color-filled)' : 'var(--panel)'}
              c={active ? 'var(--mantine-primary-color-contrast)' : undefined}
              style={{ borderRadius: 'var(--mantine-radius-md)', minHeight: 44 }}
            >
              <Text size="xs" fw={500} truncate>
                {f.label}
              </Text>
              <Text fz={26} fw={700} lh={1.1} className="num" ff="heading">
                {count}
              </Text>
            </UnstyledButton>
          )
        })}
      </SimpleGrid>

      <TextInput
        aria-label="Buscar orden"
        placeholder="Buscar por número de orden"
        leftSection={<IconSearch size={16} />}
        value={search}
        onChange={(e) => setSearch(e.currentTarget.value)}
        maw={360}
      />

      {error !== null && (
        <Alert color="red">
          {error.loading ? loadMessage(error.cause, 'la lista de órdenes') : messageFor(error.cause)}
        </Alert>
      )}

      <Paper withBorder radius="lg" style={{ overflow: 'hidden' }}>
        {loading && orders.length === 0 ? (
          <Stack p="md" gap="sm">
            {[0, 1, 2].map((i) => (
              <Skeleton key={i} h={36} />
            ))}
          </Stack>
        ) : (
          <Table highlightOnHover verticalSpacing="sm" className="stack">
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
              {visible.map((o) => (
                <Table.Tr key={o.orderId}>
                  <Table.Td fw={700}>#{o.orderId}</Table.Td>
                  <Table.Td data-label="Fecha">{dateTime(o.createdAt)}</Table.Td>
                  <Table.Td>
                    <Badge color={statusColor[o.status]} variant="light">
                      {statusLabel[o.status]}
                    </Badge>
                  </Table.Td>
                  <Table.Td data-label="Método">{modeLabel[o.paymentMode]}</Table.Td>
                  <Table.Td data-label="Proveedor">{o.provider}</Table.Td>
                  <Table.Td data-label="Monto" ta="right" className="num">
                    {money(o.amount)}
                  </Table.Td>
                  <Table.Td data-label="Comisión" ta="right" className="num">
                    {money(totalFee(o))}
                  </Table.Td>
                  <Table.Td className="wide">
                    <Group gap="xs" justify="flex-end" wrap="nowrap">
                      <Button size="xs" variant="default" onClick={() => setDetailId(o.orderId)}>
                        Detalle
                      </Button>
                      {o.status === 'Created' && (
                        <>
                          <Button
                            size="xs"
                            color="green"
                            disabled={busyId !== null}
                            loading={busyId === o.orderId}
                            onClick={() => void run(o, 'pay')}
                          >
                            Pagar
                          </Button>
                          <Button size="xs" color="red" variant="light" disabled={busyId !== null} onClick={() => setConfirmCancel(o)}>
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
        )}
        {!loading && visible.length === 0 && (
          <Stack align="center" gap={4} p="xl">
            <Text fw={600}>{orders.length === 0 ? 'Todavía no hay órdenes' : 'Ninguna orden coincide'}</Text>
            <Text c="dimmed" size="sm">
              {orders.length === 0 ? 'Las órdenes que crees aparecen aquí.' : 'Prueba con otro filtro o número.'}
            </Text>
          </Stack>
        )}
      </Paper>

      <Modal
        opened={confirmCancel !== null}
        onClose={() => setConfirmCancel(null)}
        title={<Text fw={700}>¿Cancelar la orden #{confirmCancel?.orderId}?</Text>}
        centered
      >
        <Text size="sm" mb="lg">
          Se cancela también en {confirmCancel?.provider}. Una orden cancelada ya no se puede pagar.
        </Text>
        <Group justify="flex-end" gap="xs">
          <Button variant="default" onClick={() => setConfirmCancel(null)}>
            Volver
          </Button>
          <Button color="red" onClick={cancelConfirmed}>
            Sí, cancelar
          </Button>
        </Group>
      </Modal>

      <OrderDetailDrawer orderId={detailId} onClose={() => setDetailId(null)} onLoaded={replace} />
    </Stack>
  )
}
