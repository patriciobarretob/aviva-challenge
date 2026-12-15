# API de órdenes de pago

Prueba técnica para Aviva Crédito. Una API en ASP.NET Core 10 que crea órdenes de pago y envía cada una al proveedor más barato para su método de pago (PagaFacil o CazaPagos), y un frontend en React para crear, listar, pagar y cancelar órdenes.

- Decisiones de diseño: [`DECISIONS.md`](DECISIONS.md)
- Uso de IA: [`AI_USAGE.md`](AI_USAGE.md)
- Enunciado y contratos de los proveedores: [`CHALLENGE.md`](CHALLENGE.md), [`PROVIDER_CONTRACTS.md`](PROVIDER_CONTRACTS.md)

## Levantar todo con un solo comando

Necesitas Docker y la API key de los proveedores.

1. Copia el archivo de ejemplo y pon la key en `PROVIDER_API_KEY`:

   ```bash
   cp .env.example .env
   ```

2. Levanta la API y el frontend:

   ```bash
   docker compose up --build
   ```

3. Abre http://localhost:8080.

nginx sirve el frontend y redirige `/api` al contenedor de la API, así el navegador habla con un solo origen. La primera vez tarda unos minutos porque descarga las imágenes base y compila.

La API no arranca sin `PROVIDER_API_KEY`. `.env` está en `.gitignore` y no se copia a ninguna imagen: la key llega al contenedor de la API como variable de entorno.

Para detener todo: `Ctrl+C`, o `docker compose down` si lo levantaste con `-d`.

### Prueba de humo

Con todo levantado, en otra terminal:

```bash
scripts/smoke.sh
```

Revisa la API, las rutas del frontend, el catálogo, la lista y la cotización. No crea nada en los proveedores, salvo que le pases `--create`: entonces crea una orden real en efectivo y repite su `Idempotency-Key`.

### Sin Docker

Necesitas el SDK de .NET 10 (sirve uno más nuevo: el script define `DOTNET_ROLL_FORWARD=Major`) y Node 20 o más nuevo.

```bash
./run.sh
```

La API queda en http://localhost:5080 y el frontend en http://localhost:5173 (Vite redirige `/api` a la API). No se usa el puerto 5000 porque macOS lo ocupa para AirPlay. `Ctrl+C` detiene los dos. Para la prueba de humo: `BASE_URL=http://localhost:5173 scripts/smoke.sh`.

## Tests

```bash
dotnet test Payments.slnx
npm --prefix web test
```

- `tests/Payments.UnitTests`: comisiones en cada borde de tramo, redondeo, selección de proveedor y desempate, máquina de estados de la orden, casos de uso de crear, pagar y cancelar, fallback, reconciliación, idempotencia (incluidas requests concurrentes), y los adapters de los proveedores con su pipeline de resiliencia sobre un `HttpMessageHandler` simulado.
- `tests/Payments.IntegrationTests`: la API completa con `WebApplicationFactory`, con proveedores falsos y con los adapters reales sobre un handler simulado.
- `RealProvidersTests` llaman a los proveedores reales y se saltan si `PROVIDER_API_KEY` no está en el entorno (`set -a; . ./.env; set +a` antes de `dotnet test`). Incluyen una comparación de `POST /Order/Quote` de CazaPagos contra la tabla de comisiones local.
- `web`: Vitest y React Testing Library sobre un `fetch` simulado.

Si solo tienes instalado un SDK más nuevo que .NET 10, antepón `DOTNET_ROLL_FORWARD=Major` a los comandos de .NET.

## Estructura

```
src/Payments.Domain          comisiones, selección de proveedor, Order y sus estados (sin dependencias)
src/Payments.Application     casos de uso: crear con fallback, reconciliar, pagar, cancelar, cotizar; idempotencia
src/Payments.Infrastructure  almacenamiento en memoria, adapters de proveedores, pipeline de resiliencia
src/Payments.Api             controllers, mapeo de errores a HTTP, inyección de dependencias
web/                         React + Vite + TypeScript + Mantine
scripts/probe.sh             requests usadas para conocer el comportamiento real de los proveedores
```

Agregar un proveedor es una clase que implementa `IPaymentProvider`, su regla de comisiones y un registro en la inyección de dependencias.

## API

| Método | Ruta | Notas |
|---|---|---|
| GET | `/api/products` | Catálogo |
| POST | `/api/orders/quote` | Proveedor y comisión que elegiría el create, según la tabla local. No crea nada |
| POST | `/api/orders` | Requiere el header `Idempotency-Key`. 201 creada, 202 resultado desconocido, 502 rechazada por el proveedor, 503 ningún proveedor respondió, 422 ningún proveedor acepta el método |
| GET | `/api/orders` | Lista local, no llama a los proveedores |
| GET | `/api/orders/{id}` | Actualiza el estado con el proveedor; `stale: true` si no respondió |
| POST | `/api/orders/{id}/pay` | Cambia el estado solo cuando el proveedor confirma |
| POST | `/api/orders/{id}/cancel` | Igual |

Las órdenes se guardan en memoria: al reiniciar la API se pierden las órdenes locales (siguen existiendo en los proveedores).

## Limitaciones conocidas

- **La reconciliación es una heurística.** Los proveedores no aceptan una referencia nuestra, así que una orden cuyo create se quedó sin respuesta se busca en el `GET /Order` del proveedor por método de pago y productos. Dos órdenes idénticas pueden ser ambiguas; en ese caso la orden queda `Unknown`.
- **Una orden ilegible bloquea la reconciliación de ese proveedor.** Si una orden del proveedor viene sin `status` o con `None`, toda la respuesta de `GET /Order` se considera ilegible, y las órdenes pendientes con ese proveedor quedan `Unknown` (y su detalle `stale`) hasta que responda bien. Falla de forma visible a propósito, en vez de adivinar un estado.
- **Los proveedores devuelven la API key** en el campo `createdBy` de la respuesta del create. Los adapters nunca leen ese campo ni ponen el body de una respuesta en logs o excepciones; `scripts/probe.sh` la oculta.
- El frontend carga la fuente Inter desde Google Fonts; sin internet usa las fuentes del sistema.
