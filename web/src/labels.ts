import type { FailureReason, OrderStatus, PaymentMode } from './api/types'

// Textos de la UI para los valores de la API, en un solo lugar.

export const modeLabel: Record<PaymentMode, string> = {
  Cash: 'Efectivo',
  Card: 'Tarjeta',
  Transfer: 'Transferencia',
}

export const statusLabel: Record<OrderStatus, string> = {
  Creating: 'Creando',
  Created: 'Creada',
  Paid: 'Pagada',
  Cancelled: 'Cancelada',
  Failed: 'Fallida',
  Unknown: 'Sin confirmar',
}

export const statusColor: Record<OrderStatus, string> = {
  Creating: 'gray',
  Created: 'blue',
  Paid: 'green',
  Cancelled: 'dark',
  Failed: 'red',
  Unknown: 'yellow',
}

export const failureLabel: Record<FailureReason, string> = {
  ProviderRejected: 'El proveedor rechazó la orden.',
  NoProviderReached: 'No se pudo contactar a ningún proveedor.',
  NotFoundAtProvider: 'El proveedor no tiene registrada la orden.',
}

const currency = new Intl.NumberFormat('es-MX', { style: 'currency', currency: 'MXN' })

export const money = (value: number) => currency.format(value)

export const dateTime = (iso: string) =>
  new Date(iso).toLocaleString('es-MX', { dateStyle: 'short', timeStyle: 'short' })
