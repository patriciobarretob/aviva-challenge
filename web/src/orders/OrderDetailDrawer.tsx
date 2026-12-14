import { Alert, Badge, Divider, Drawer, Group, SimpleGrid, Skeleton, Stack, Text } from '@mantine/core'
import { useMediaQuery } from '@mantine/hooks'
import { type ReactNode, useEffect, useState } from 'react'
import { api } from '../api/client'
import type { MoneyLine, Order } from '../api/types'
import { messageFor } from '../errors'
import { dateTime, failureLabel, modeLabel, money, statusColor, statusLabel } from '../labels'

interface Props {
  orderId: number | null
  onClose: () => void
  /** El detalle refresca o reconcilia la orden con el proveedor; el grid se actualiza con eso. */
  onLoaded: (order: Order) => void
}

/** Información completa de una orden, leída del detalle de la API, como un recibo en un panel lateral. */
export function OrderDetailDrawer({ orderId, onClose, onLoaded }: Props) {
  // En pantallas angostas el panel ocupa toda la pantalla.
  const narrow = useMediaQuery('(max-width: 48em)')
  return (
    <Drawer
      opened={orderId !== null}
      onClose={onClose}
      position="right"
      size={narrow ? '100%' : 'md'}
      title={<Text fw={700} fz="lg">{`Orden #${orderId ?? ''}`}</Text>}
    >
      {/* La key remonta el contenido por orden, así arranca vacío sin resetear estado a mano. */}
      {orderId !== null && <DetailLoader key={orderId} orderId={orderId} onLoaded={onLoaded} />}
    </Drawer>
  )
}

function DetailLoader({ orderId, onLoaded }: { orderId: number; onLoaded: (order: Order) => void }) {
  const [order, setOrder] = useState<Order | null>(null)
  const [error, setError] = useState<unknown>(null)

  useEffect(() => {
    let active = true
    api.getOrder(orderId).then(
      (loaded) => {
        if (active) {
          setOrder(loaded)
          onLoaded(loaded)
        }
      },
      (e) => active && setError(e),
    )
    return () => {
      active = false
    }
  }, [orderId, onLoaded])

  if (error !== null) {
    return <Alert color="red">{messageFor(error)}</Alert>
  }
  if (order === null) {
    return (
      <Stack>
        <Skeleton h={60} />
        <Skeleton h={120} />
        <Skeleton h={120} />
      </Stack>
    )
  }
  return <Detail order={order} />
}

function Detail({ order }: { order: Order }) {
  const fee = order.fees.reduce((sum, f) => sum + f.amount, 0)
  return (
    <Stack gap="lg">
      {order.stale && <Alert color="yellow">El proveedor no respondió: este dato no está verificado.</Alert>}

      <Group justify="space-between" align="flex-start">
        <Badge color={statusColor[order.status]} size="lg" variant="light">
          {statusLabel[order.status]}
        </Badge>
        <Stack gap={0} align="flex-end">
          <Text size="xs" c="dimmed">
            Monto (productos)
          </Text>
          <Text fz={28} fw={700} lh={1.1} className="num" ff="heading">
            {money(order.amount)}
          </Text>
        </Stack>
      </Group>

      {order.failureReason && <Alert color="red">{failureLabel[order.failureReason]}</Alert>}

      <SimpleGrid cols={2} spacing="sm">
        <Field label="Método">{modeLabel[order.paymentMode]}</Field>
        <Field label="Proveedor">{order.provider}</Field>
        <Field label="Fecha">{dateTime(order.createdAt)}</Field>
        <Field label="Id en el proveedor">{order.providerOrderId ?? '-'}</Field>
      </SimpleGrid>

      <Divider />
      <Lines title="Productos" lines={order.products.map((p) => ({ name: p.name, amount: p.unitPrice }))} />
      <Lines title="Comisiones" lines={order.fees} />
      {order.taxes.length > 0 && <Lines title="Impuestos (informados por el proveedor)" lines={order.taxes} />}
      {order.fees.length > 1 && (
        <Group justify="space-between">
          <Text fw={600}>Comisión total</Text>
          <Text fw={600} c="var(--money)" className="num">
            {money(fee)}
          </Text>
        </Group>
      )}
    </Stack>
  )
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div>
      <Text size="xs" c="dimmed">
        {label}
      </Text>
      <Text size="sm" fw={500} style={{ overflowWrap: 'anywhere' }}>
        {children}
      </Text>
    </div>
  )
}

function Lines({ title, lines }: { title: string; lines: MoneyLine[] }) {
  return (
    <div>
      <Text fw={600} mb={6}>
        {title}
      </Text>
      {lines.length === 0 ? (
        <Text size="sm" c="dimmed">
          Ninguna
        </Text>
      ) : (
        <Stack gap={4}>
          {lines.map((line, i) => (
            <Group key={i} justify="space-between" wrap="nowrap">
              <Text size="sm">{line.name}</Text>
              <Text size="sm" className="num">
                {money(line.amount)}
              </Text>
            </Group>
          ))}
        </Stack>
      )}
    </div>
  )
}
