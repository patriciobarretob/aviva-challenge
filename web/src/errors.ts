import { ApiError } from './api/client'

/**
 * Mensaje para cargar el catálogo o la lista. Esas lecturas no consultan a los proveedores, así que
 * un 502/503 viene de nuestra API o del proxy, y el mensaje no debe culpar a un proveedor.
 */
export function loadMessage(error: unknown, what: string): string {
  if (error instanceof ApiError && error.status === 0) {
    return messageFor(error)
  }
  return `No se pudo cargar ${what}. Intenta de nuevo en unos momentos.`
}

/** Mensaje para el usuario según el código HTTP. Un solo mapa para todas las pantallas. */
export function messageFor(error: unknown): string {
  const status = error instanceof ApiError ? error.status : -1
  switch (status) {
    case 0:
      return 'Sin conexión con el servidor. Revisa tu conexión e intenta de nuevo.'
    case 400:
      return 'Los datos de la orden no son válidos.'
    case 404:
      return 'La orden no existe.'
    case 409:
      return 'La orden ya no permite esta acción. Actualiza la lista para ver su estado.'
    case 422:
      return 'Ningún proveedor acepta ese método de pago para esta orden.'
    case 502:
      return 'El proveedor rechazó la operación.'
    case 503:
      return 'El proveedor no está disponible. Intenta de nuevo en unos momentos.'
    default:
      return 'Ocurrió un error inesperado. Intenta de nuevo.'
  }
}
