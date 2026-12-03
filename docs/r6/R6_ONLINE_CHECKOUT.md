# R6.1 — Checkout online y máquina de estados

**Estado:** implementado; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md` (E1, E2 y E3 aprobadas por Tomi el 2026-12-03)

## Alcance

Primer corte de R6. El responsable paga online, desde el portal, cuotas completas de una disciplina. La pasarela queda detrás de un puerto propio (`IPaymentGateway`) y en este corte se usa un **simulador determinístico**; no hay red, credenciales ni dinero real. El adaptador de Mercado Pago (Checkout Pro, E1) llega en R6.4 sin cambiar estas reglas.

Respecto del plan, este corte ya incluye la imputación de un pago aprobado, que se obtiene **consultando** a la pasarela. R6.2 suma la otra vía de entrada (webhooks autenticados con inbox/outbox), el barrido periódico en el Worker y los avisos al responsable.

## Comportamiento implementado

### Portal del responsable

- `POST /api/portal/payment-preview` informa, además de la deuda, el cargo de servicio del 5% por cuota (`ServiceCharge`), el total online (`OnlineTotal`), si hay pasarela (`OnlinePaymentAvailable`) y si la selección es de una sola disciplina (`SingleDiscipline`).
- `POST /api/portal/checkouts` (antiforgery, `Idempotency-Key`): valida que las cuotas sean pendientes y de vínculos vigentes (lo ajeno responde igual que lo inexistente, AC-016-16), que sean de **una sola disciplina** (`422 mixed_disciplines`, SPEC-017) y crea el checkout.
- `GET /api/portal/checkouts/{id}` consulta el estado real a la pasarela antes de responder (cerrar la pantalla no cancela el pago, SPEC-019). `GET /api/portal/checkouts` lista los últimos intentos.
- El frontend muestra el desglose, el botón **Pagar online**, el estado al volver de la pasarela (con consulta cada 5 s mientras está en curso) y el historial de intentos.

### Importe (E2 y E3)

- Cada ítem congela cuota y recargo a la fecha de creación, más su cargo de servicio del 5% redondeado al centavo. Total del responsable = cuotas + recargos + cargo de servicio. El cargo se informa a la pasarela como comisión del marketplace.
- El checkout vence a los 60 minutos (`TuCuota:Payments:CheckoutLifetimeMinutes`, configurable). Si se aprueba dentro de la vigencia, la cuota se cancela por el importe congelado aunque el recargo haya cambiado de tramo.
- Los pagos externos no llevan cargo de servicio.

### Máquina de estados

| Estado | Significado | Cuotas |
|---|---|---|
| `Created` | Registrado; todavía sin sesión de pasarela | protegidas |
| `Pending` | Sesión entregada; el responsable puede pagar | protegidas |
| `Approved` | Cobro confirmado por consulta e imputado | pagadas |
| `Rejected` / `Expired` / `Cancelled` | Resultado final informado por la pasarela | liberadas |
| `Failed` | La pasarela nunca entregó sesión (no hubo forma de pagar) | liberadas |
| `Uncertain` | Aprobado con importe distinto, sin ID de pago o con cuotas ya no pendientes | protegidas, sin imputar |

- Sólo `Created → Pending|Failed` y `Pending → Approved|Rejected|Expired|Cancelled|Uncertain`. Los estados finales no cambian (trigger en la base).
- Un tiempo interno nunca vence un checkout: sólo la pasarela informa `Expired`. Una consulta fallida deja el estado intacto y registra `LastSyncError`.
- La resolución de un `Uncertain` es R6.6 (superadministrador con evidencia).

### Protección contra doble cobro

- Índice único parcial `ux_checkout_items_active_hold`: una cuota no puede estar en dos checkouts abiertos (`409 fee_in_checkout`).
- Mientras haya un checkout abierto, el club tampoco registra un pago externo de esa cuota (`409 fee_in_online_checkout`). El bloqueo `FOR UPDATE` de la cuota serializa ambas operaciones. Es un cambio respecto de R5: el administrador espera el resultado del pago online.
- La aprobación bloquea el checkout (`FOR UPDATE`), crea el pago con clave idempotente `checkout:{id}`, imputa con `FeeSettlementService.SettleAsync` (origen `Gateway`) y cuenta cada cuota para el mínimo comercial (`RecordGatewayPaymentAsync`) en una única transacción. Varias consultas simultáneas producen un único pago.
- La pasarela nunca se invoca con transacciones abiertas ni cuotas bloqueadas.

### Pago online en el resto del sistema

- `GET /api/payments` muestra el pago con origen `Gateway` y medio igual al proveedor; el tablero lo suma en recaudación online.
- La reversión de R5 sigue siendo exclusiva de pagos externos (`422 only_external_payments`); la devolución online es R10.

### Desglose estimado de neto (E2)

- `GET /api/payments/online-estimate?amount=` (administradores del club): importe, cargo de servicio, total del responsable, costo estimado de pasarela y neto estimado para la disciplina.
- `GET`/`POST /api/payments/gateway-cost-rates` (superadministrador): tasa por proveedor, vigente desde su carga. La tabla es de sólo inserción; la historia es la auditoría. Sin tasa, el desglose muestra "Sin tasa configurada".
- El formulario de importe por categoría muestra el desglose al escribir el importe.

### Simulador

- Se registra con `TuCuota:Payments:Gateway = Simulator` y es el valor por defecto sólo en Desarrollo. Fuera de Desarrollo, sin configuración, no hay pasarela y el pago online queda deshabilitado; un proveedor no implementado impide arrancar la API.
- `/simulador-pago/{referencia}` (frontend) y `/api/dev/gateway-simulator/{referencia}` (API, sólo con el simulador) permiten aprobar, rechazar o cancelar como lo haría el pagador. Las pruebas también simulan importes distintos e indisponibilidad.
- El estado del simulador vive en memoria del proceso de la API: se pierde al reiniciar y la consulta de esos checkouts falla sin cambiar su estado.

## Consistencia y seguridad

- Esquema `payments`: `checkouts`, `checkout_items` (filtros EF y RLS forzada por club y disciplina) y `gateway_cost_rates` (configuración global).
- Triggers: importes, identidad y estados finales del checkout inmutables; un ítem sólo puede liberar su protección; tasas de sólo inserción.
- Auditoría `payment.checkout.created|pending|failed|approved|rejected|expired|cancelled|uncertain` en Payments y `fee.settled` en Billing.

## Evidencia

- `OnlineCheckoutTests.GuardianPaysOnlineOnceAndFailedOrUncertainResultsNeverSettleFees`: desglose y disciplina única; idempotencia y reutilización de clave; protección frente a otro checkout y a un pago externo; rechazo; vencimiento sólo por la pasarela y consulta fallida sin cambio de estado; aprobación con cinco consultas simultáneas y un único pago; recaudación online en el tablero; conteo comercial por cuota (AC-005-06); importe distinto que queda incierto sin imputar; pasarela caída al crear; triggers de inmutabilidad.
- `OnlineCheckoutTests.DisciplineAdministratorSeesEstimatedNetWithConfiguredGatewayRate`: desglose con y sin tasa, permisos y validación.
- `GuardianPortalTests` actualizado: con pasarela, el detalle previo informa disponibilidad y disciplina única.

## Pendiente para los cortes siguientes

- R6.2: webhooks con firma, inbox/outbox, barrido de checkouts abiertos en el Worker y aviso al responsable del pago aprobado.
- R6.3–R6.4: cuenta receptora OAuth por disciplina y adaptador de Mercado Pago con credenciales de prueba (E14).
- R6.6: resolución excepcional de `Uncertain`.
