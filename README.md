# API de órdenes de pago

Prueba técnica para Aviva Crédito. Una API en ASP.NET Core 10 que crea órdenes de pago y envía cada una al proveedor más barato para su método de pago (PagaFacil o CazaPagos), y un frontend en React para crear, listar, pagar y cancelar órdenes.

- Decisiones de diseño: [`DECISIONS.md`](DECISIONS.md)
- Uso de IA: [`AI_USAGE.md`](AI_USAGE.md)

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

La primera vez tarda unos minutos porque descarga las imágenes base y compila. Para detener todo: `Ctrl+C`.

## Sin Docker

Necesitas el SDK de .NET 10 y Node 20 o más nuevo.

```bash
./run.sh
```

La API queda en http://localhost:5080 y el frontend en http://localhost:5173. `Ctrl+C` detiene los dos.

## Tests

```bash
dotnet test Payments.slnx
npm --prefix web test
```

Los tests contra los proveedores reales se saltan si `PROVIDER_API_KEY` no está en el entorno. Para correrlos: `set -a; . ./.env; set +a` antes de `dotnet test`.

Si solo tienes instalado un SDK más nuevo que .NET 10, antepón `DOTNET_ROLL_FORWARD=Major` a los comandos de .NET.
