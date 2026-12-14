import {
  ActionIcon,
  Alert,
  Anchor,
  Box,
  Button,
  Checkbox,
  Divider,
  Grid,
  Group,
  Paper,
  Radio,
  SimpleGrid,
  Skeleton,
  Stack,
  Text,
  Title,
} from '@mantine/core'
import { useMediaQuery } from '@mantine/hooks'
import { IconBuildingBank, IconCash, IconCreditCard, IconX } from '@tabler/icons-react'
import { type ReactElement, useEffect, useMemo, useRef, useState } from 'react'
import { Link } from 'react-router'
import { ApiError, api } from '../api/client'
import type { CreateOrderBody, PaymentMode, Product } from '../api/types'
import { loadMessage, messageFor } from '../errors'
import { modeLabel, money } from '../labels'
import { type CreateOutcome, useCreateOrder } from '../orders/useCreateOrder'
import { type QuoteState, useQuote } from './useQuote'

const modes: { mode: PaymentMode; icon: typeof IconCash }[] = [
  { mode: 'Cash', icon: IconCash },
  { mode: 'Card', icon: IconCreditCard },
  { mode: 'Transfer', icon: IconBuildingBank },
]

/** Pantalla 1: catálogo a la izquierda y la orden en armado a la derecha, como un checkout. */
export function ProductsPage() {
  const [products, setProducts] = useState<Product[] | null>(null)
  const [loadError, setLoadError] = useState<unknown>(null)
  const [selected, setSelected] = useState<Set<number>>(new Set())
  const [mode, setMode] = useState<PaymentMode | null>(null)
  const [outcome, setOutcome] = useState<CreateOutcome | null>(null)
  const { submit, sending } = useCreateOrder()
  // Debajo del breakpoint md el resumen queda bajo el catálogo; una barra fija lleva hasta él.
  const narrow = useMediaQuery('(max-width: 62em)')
  const summaryRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    api.getProducts().then(setProducts, setLoadError)
  }, [])

  // En el orden del catálogo, no en el orden en que se marcaron.
  const chosen = useMemo(() => (products ?? []).filter((p) => selected.has(p.id)), [products, selected])
  const total = chosen.reduce((sum, p) => sum + p.unitPrice, 0)

  const body: CreateOrderBody | null = useMemo(
    () =>
      chosen.length > 0 && mode !== null
        ? { paymentMode: mode, products: chosen.map((p) => ({ name: p.name, unitPrice: p.unitPrice })) }
        : null,
    [chosen, mode],
  )
  const quote = useQuote(body)
  // 422: ningún proveedor acepta el método. Crear la orden solo daría el mismo error.
  const noProvider = quote.status === 'error' && quote.error instanceof ApiError && quote.error.status === 422

  function toggle(id: number) {
    // Empezar a armar otra orden oculta el resultado de la anterior.
    setOutcome(null)
    setSelected((current) => {
      const next = new Set(current)
      if (!next.delete(id)) {
        next.add(id)
      }
      return next
    })
  }

  async function create() {
    if (body === null) {
      return
    }
    const result = await submit(body)
    if (result) {
      setOutcome(result)
      // Misma regla que la key: si el servidor ya tiene una orden (201 o 202), la selección se limpia.
      // Sin orden, o con una fallida, se conserva para reintentar la misma compra. El método queda.
      if ('order' in result) {
        setSelected(new Set())
      }
    }
  }

  return (
    <Stack gap="lg" pb={narrow && chosen.length > 0 ? 72 : 0}>
      <Title order={1} fz={{ base: 28, sm: 40 }} lh={1.05}>
        Nueva orden de pago
      </Title>
      {loadError !== null && <Alert color="red">{loadMessage(loadError, 'el catálogo')}</Alert>}

      <Grid gap="xl">
        <Grid.Col span={{ base: 12, md: 7 }}>
          <Text fw={600} mb="xs">
            Elige los productos
          </Text>
          <SimpleGrid cols={2} spacing="sm">
            {products === null && loadError === null
              ? Array.from({ length: 6 }, (_, i) => <Skeleton key={i} h={72} radius="md" />)
              : (products ?? []).map((p) => (
                  <Checkbox.Card
                    key={p.id}
                    aria-label={p.name}
                    checked={selected.has(p.id)}
                    onChange={() => toggle(p.id)}
                    radius="md"
                    p={{ base: 'sm', sm: 'md' }}
                  >
                    <Group wrap="nowrap" align="flex-start" gap="xs">
                      <Checkbox.Indicator mt={2} size="sm" />
                      <Box style={{ flex: 1 }}>
                        <Text fw={500}>{p.name}</Text>
                        <Text c="dimmed" className="num">
                          {money(p.unitPrice)}
                        </Text>
                      </Box>
                    </Group>
                  </Checkbox.Card>
                ))}
          </SimpleGrid>
        </Grid.Col>

        <Grid.Col span={{ base: 12, md: 5 }}>
          <Paper ref={summaryRef} p="lg" radius="lg" bg="var(--panel)" pos="sticky" top={80} style={{ scrollMarginTop: 72 }}>
            <Stack gap="md">
              <Title order={3}>Tu orden</Title>
              <Summary chosen={chosen} onRemove={toggle} />

              <Radio.Group label="Método de pago" value={mode} onChange={(value) => setMode(value as PaymentMode)}>
                <SimpleGrid cols={3} spacing="xs" mt="xs">
                  {modes.map(({ mode: m, icon: Icon }) => (
                    <Radio.Card key={m} value={m} aria-label={modeLabel[m]} radius="md" p="sm" bg="var(--mantine-color-body)">
                      <Stack gap={4} align="center">
                        <Icon size={26} stroke={1.6} />
                        <Text size="sm" fw={500} ta="center">
                          {modeLabel[m]}
                        </Text>
                      </Stack>
                    </Radio.Card>
                  ))}
                </SimpleGrid>
              </Radio.Group>

              <Preview quote={quote} />

              <Divider />
              <Text fz={28} fw={700} className="num" lh={1.1}>
                Total: {money(total)}
              </Text>
              <Button size="lg" fullWidth onClick={create} loading={sending} disabled={body === null || noProvider || sending}>
                Crear orden
              </Button>

              {outcome && <OutcomeMessage outcome={outcome} />}
            </Stack>
          </Paper>
        </Grid.Col>
      </Grid>

      {narrow && chosen.length > 0 && (
        <Group className="order-bar" justify="space-between" wrap="nowrap">
          <Text fw={600} className="num">
            {chosen.length} {chosen.length === 1 ? 'producto' : 'productos'} · {money(total)}
          </Text>
          <Button variant="white" c="#121518" onClick={() => summaryRef.current?.scrollIntoView({ behavior: 'smooth' })}>
            Revisar orden
          </Button>
        </Group>
      )}
    </Stack>
  )
}

function Summary({ chosen, onRemove }: { chosen: Product[]; onRemove: (id: number) => void }) {
  if (chosen.length === 0) {
    return <Text c="dimmed">Elige productos del catálogo.</Text>
  }
  return (
    <Stack gap={6}>
      {chosen.map((p) => (
        <Group key={p.id} justify="space-between" wrap="nowrap" gap="xs">
          <Text truncate>{p.name}</Text>
          <Group gap={4} wrap="nowrap">
            <Text className="num">{money(p.unitPrice)}</Text>
            <ActionIcon variant="subtle" color="gray" aria-label={`Quitar ${p.name}`} onClick={() => onRemove(p.id)}>
              <IconX size={16} />
            </ActionIcon>
          </Group>
        </Group>
      ))}
    </Stack>
  )
}

/** Qué proveedor elegiría el create y con qué comisión, antes de crear. */
function Preview({ quote }: { quote: QuoteState }) {
  switch (quote.status) {
    case 'idle':
      return null
    case 'loading':
      return <Skeleton h={64} radius="md" />
    case 'error':
      return (
        <Alert color="red" variant="light">
          {quote.error instanceof ApiError && quote.error.status === 422
            ? messageFor(quote.error)
            : 'No se pudo calcular la comisión. Puedes crear la orden igual.'}
        </Alert>
      )
    case 'ready': {
      const others = quote.quote.ranking.slice(1)
      return (
        <Paper p="sm" radius="md" bg="var(--mantine-color-body)">
          <Text fw={600}>Se cobrará con {quote.quote.provider}</Text>
          <Text c="var(--money)" fw={600} className="num">
            Comisión estimada: {money(quote.quote.fee)}
          </Text>
          {others.length > 0 && (
            <Text size="sm" c="dimmed" mt={4}>
              Es el más barato. Otras opciones:{' '}
              {others.map((o) => (
                <span key={o.provider} className="num">
                  {o.provider}: {money(o.fee)}
                </span>
              ))}
            </Text>
          )}
          <Text size="xs" c="dimmed" mt={4}>
            Estimada con la tabla de comisiones. La orden guarda la que cobre el proveedor.
          </Text>
        </Paper>
      )
    }
  }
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
  const actions = (
    <>
      {' '}
      <Anchor component={Link} to="/orders" size="sm">
        Ver órdenes
      </Anchor>
    </>
  )

  // Un reintento con la misma key devuelve la orden con su estado actual, no una foto del create.
  // El switch cubre todos los estados y el retorno es ReactElement (no undefined): un estado
  // nuevo no compila hasta decidir su mensaje.
  switch (order.status) {
    case 'Created': {
      const fee = order.fees.reduce((sum, f) => sum + f.amount, 0)
      return (
        <Alert color="green">
          Orden #{order.orderId} creada con {order.provider}. Comisión: {money(fee)}.{actions}
        </Alert>
      )
    }
    case 'Creating':
    case 'Unknown':
      // 202: el proveedor no respondió a tiempo. El detalle la reconcilia.
      return (
        <Alert color="yellow">
          Orden #{order.orderId} registrada, pero el proveedor no confirmó a tiempo. Revisa su detalle en unos
          momentos.{actions}
        </Alert>
      )
    case 'Paid':
    case 'Cancelled':
      return (
        <Alert color="blue">
          La orden #{order.orderId} ya estaba registrada y está {order.status === 'Paid' ? 'pagada' : 'cancelada'}. No
          se creó una orden nueva.{actions}
        </Alert>
      )
    case 'Failed':
      // La API responde 502/503 para una orden fallida; se cubre por si llega con 2xx.
      return (
        <Alert color="red">
          La orden #{order.orderId} quedó registrada como fallida.{actions}
        </Alert>
      )
  }
}
