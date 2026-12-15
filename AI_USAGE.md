# Uso de IA

## Cómo la usé

1. Usé Claude para revisar el challenge, repasar las instrucciones y entender bien lo que se tenía que hacer.
2. Creé el repo y pasé a Claude Code para empezar la implementación.
3. Creé un plan en Claude Code tomando las decisiones importantes.
4. Pedí dividir el plan en fases, cada una con sus unit tests escritos antes del código y validados al final de la fase.
5. Después de cada fase usé otro modelo (6 Luna) para revisar el código, y también lo revisé yo.

## Decisiones que tomé

- Controllers en vez de Minimal APIs.
- Vista previa del proveedor y la comisión antes de crear la orden, calculada en el backend para no copiar la tabla de comisiones al frontend.
- Limpiar los productos seleccionados después de crear una orden.

## Sugerencias que descarté o corregí

- **Fallback de proveedor.** La IA recomendó no hacer fallback cuando el proveedor más barato está caído. Elegí pasar al siguiente, pero solo si la request nunca salió (circuito abierto, conexión rechazada, DNS), porque ahí es seguro que el primero no creó la orden.
- **Status `None` del proveedor.** La IA propuso tratarlo como `Pending`. Lo cambié a ilegible: es el valor por defecto del enum, el probe nunca lo devolvió y prefiero un fallo visible a un estado equivocado.
- **Estados pendientes en pagar y cancelar.** La IA propuso `CancelPending`. Lo quité: pagar y cancelar ya tienen el id del proveedor y repetirlos devuelve 200, así que alcanza con reintentar.
- **Bugs encontrados en las revisiones:** el `Order` exponía listas mutables, y la reconciliación podía vincular una orden del proveedor a dos órdenes locales.
- **README.** La IA agregó secciones que el brief no pedía; lo recorté a cómo correr el proyecto y los tests.

El detalle está en [`docs/ai-log.md`](docs/ai-log.md): la bitácora que llevó Claude Code durante el trabajo (en inglés), con cada propuesta y lo que acepté, cambié o descarté.
