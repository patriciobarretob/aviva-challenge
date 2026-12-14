import { Alert, Badge, Group, Loader, Modal, SimpleGrid, Stack, Table, Text, Title } from '@mantine/core'
import { useEffect, useState } from 'react'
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

/** Información completa de una orden, leída del detalle de la API. */
export function OrderDetailModal({ orderId, onClose, onLoaded }: Props) {
  return (
    <Modal opened={orderId !== null} onClose={onClose} title={`Orden #${orderId ?? ''}`} size="lg">
      {/* La key remonta el contenido por orden, así arranca vacío sin resetear estado a mano. */}
      {orderId !== null && <DetailLoader key={orderId} orderId={orderId} onLoaded={onLoaded} />}
    </Modal>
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
  return order === null ? <Loader /> : <Detail order={order} />
}

function Detail({ order }: { order: Order }) {
  return (
    <Stack>
      {order.stale && (
        <Alert color="yellow">El proveedor no respondió: este dato no está verificado.</Alert>
      )}

      <SimpleGrid cols={{ base: 1, xs: 2 }} spacing="xs">
        <Field label="Estado">
          <Badge color={statusColor[order.status]}>{statusLabel[order.status]}</Badge>
        </Field>
        <Field label="Método">{modeLabel[order.paymentMode]}</Field>
        <Field label="Proveedor">{order.provider}</Field>
        <Field label="Id en el proveedor">{order.providerOrderId ?? '-'}</Field>
        <Field label="Fecha">{dateTime(order.createdAt)}</Field>
        <Field label="Monto (productos)">{money(order.amount)}</Field>
      </SimpleGrid>

      {order.failureReason && <Alert color="red">{failureLabel[order.failureReason]}</Alert>}

      <Lines title="Productos" lines={order.products.map((p) => ({ name: p.name, amount: p.unitPrice }))} />
      <Lines title="Comisiones" lines={order.fees} />
      {order.taxes.length > 0 && <Lines title="Impuestos (informados por el proveedor)" lines={order.taxes} />}
    </Stack>
  )
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <Group gap="xs" wrap="nowrap">
      <Text c="dimmed" size="sm">
        {label}:
      </Text>
      <Text size="sm" component="div">
        {children}
      </Text>
    </Group>
  )
}

function Lines({ title, lines }: { title: string; lines: MoneyLine[] }) {
  return (
    <div>
      <Title order={5} mb={4}>
        {title}
      </Title>
      {lines.length === 0 ? (
        <Text size="sm" c="dimmed">
          Ninguna
        </Text>
      ) : (
        <Table>
          <Table.Tbody>
            {lines.map((line, i) => (
              <Table.Tr key={i}>
                <Table.Td>{line.name}</Table.Td>
                <Table.Td ta="right">{money(line.amount)}</Table.Td>
              </Table.Tr>
            ))}
          </Table.Tbody>
        </Table>
      )}
    </div>
  )
}
