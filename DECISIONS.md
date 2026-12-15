# Decisiones

## Supuestos

1. El monto es la suma de los precios de los productos ya que el brief no dice si el monto incluye comisiones
2. El límite superior de cada tramo está incluido porque el brief es ambiguo en los bordes
3. Dinero en decimal, redondeado a 2 decimales con AwayFromZero, y el desempate por orden de registro porque con double hay errores de redondeo
4. La orden guarda la comisión que cobra el proveedor, no la que calculamos ya que lo que se le cobra al cliente es lo que cobra el proveedor
5. Los proveedores no validan casi nada, así que la validación es nuestra porque en el probe, los proveedores aceptaron una lista de productos vacía y un precio cero

## Trade-offs de diseño

1. El POST de create nunca se reintenta, y la orden se guarda local antes de llamar al proveedor
   Pros:

- Nunca creamos una orden duplicada por culpa nuestra
- Es facil de explicar y de probar: hay un test que verifica que el POST se manda una sola vez
- GET, pagar y cancelar sí se reintentan, porque repetirlos devuelve 200 sin efectos extra
  Contras:
- Un fallo de red pasajero, que un reintento habría resuelto, termina en Unknown en vez de en Created
- El cliente ve "sin confirmar" más seguido

2. La reconciliación de una orden Unknown es heurística
   Pros:

- Resuelve la mayoría de los casos sin intervención: una orden Unknown termina en Created o Failed con solo abrir el detalle
- Es conservadora: con más de un candidato no elige. Prefiere quedarse en Unknown antes que vincular la orden equivocada
  Contras:
- Puede vincular la orden equivocada en casos poco comunes

3. Fallback al siguiente proveedor solo si la request nunca salió
   Pros:

- El cliente consigue su orden cuando el más barato está caído y existe una alternativa
- No puede duplicar: solo pasa al siguiente proveedor cuando es seguro que el primero no recibió nada
  Contras:
- El cliente puede pagar más de lo que vio en la vista previa

4. Pagar y cancelar sin estados pendientes

- Máquina de estados más chica: solo Created, Paid y Cancelled
- El estado local nunca dice algo que el proveedor no confirmó
  Contras:
- Si el proveedor aplicó el pago pero la respuesta se perdió en todos los reintentos, el proveedor dice Paid y nosotros Created

5. Todo se guarda en memoria
   Pros:

- Se levanta con un comando sin necesidad de base de datos
- Los tests son rápidos y no dependen de nada externo
  Contras:
- Al reiniciar se pierde todo

## Qué haría distinto con más tiempo

1. Una base de datos en vez de memoria
2. Consultar al proveedor antes de pagar o cancelar
3. Reconciliación en segundo plano
4. Pedirles a los proveedores una referencia o una idempotency key
5. Ajustar la resiliencia con datos reales
