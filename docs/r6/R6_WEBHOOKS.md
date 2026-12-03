# R6.2 — Webhooks, inbox/outbox y barrido

**Estado:** implementado; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md`; continúa `R6_ONLINE_CHECKOUT.md`

## Alcance

Un pago online se confirma aunque el responsable cierre la pantalla y no vuelva al portal. La pasarela avisa por webhook; TuCuota guarda el aviso, consulta el estado real y aplica el resultado con la misma lógica idempotente de R6.1. Un barrido periódico cubre los avisos perdidos y los vencimientos. El aviso al responsable sale desde un outbox con reintentos.

## Comportamiento implementado

### Recepción (`POST /api/payments/webhooks/{proveedor}`)

- Ruta anónima, sin antiforgery, con límite de 300 avisos por minuto por origen y cuerpo máximo de 16 KB. Responde a un proveedor distinto del configurado con `404`.
- Firma con el esquema de Mercado Pago: encabezado `x-signature: ts=…,v1=…`, donde `v1` es HMAC-SHA256 del manifiesto `id:{data.id};request-id:{x-request-id};ts:{ts};`. Se compara en tiempo constante. Firma inválida → `401` y registro en el log, sin guardar nada.
- El `data.id` firmado es el de la consulta (`?data.id=`); si el cuerpo trae otro, el aviso se rechaza (`400`).
- Secreto en `TuCuota:Payments:WebhookSecret`. Con el simulador, si no se configura, se usa el que genera el simulador al arrancar.
- El aviso se guarda en `payments.gateway_inbox`, único por proveedor + tópico + recurso + id de notificación: un reenvío responde `200` y no se duplica. No se guarda el cuerpo ni datos personales.

### Procesamiento (`GatewayProcessor`)

Corre en el proceso de la API cada 15 s (`ProcessorIntervalSeconds`; se desactiva con `BackgroundProcessing = false`). Toma filas con `FOR UPDATE SKIP LOCKED`, así que varias instancias no procesan lo mismo.

1. **Inbox.** Para el tópico `payment`, consulta el pago a la pasarela, obtiene su referencia externa y aplica `OnlineCheckoutService.SyncAsync`. **El contenido del webhook nunca cambia un estado.** Si la pasarela no responde, el evento se reintenta con espera exponencial (15 s, 30 s, … hasta 1 h); después de 10 intentos queda `Failed` para revisión operativa. Tópicos no soportados o pagos ajenos quedan `Ignored`.
2. **Barrido.** Consulta los checkouts abiertos (`Created` o `Pending`) que no se consultaron en los últimos 120 s (`SweepAfterSeconds`). Así se detectan vencimientos y webhooks perdidos.
3. **Outbox.** La aprobación de R6.1 escribe, en la misma transacción que imputa las cuotas, un mensaje `payment.online.approved` en `payments.outbox`. El despachador envía el aviso y lo marca `Dispatched`; un fallo se reintenta igual que el inbox.

### Referencia externa

La sesión de pasarela lleva `external_reference = tc1.{club}.{disciplina}.{checkout}`. Así se enruta un aviso que llega sin club, sin tabla global de checkouts ni datos personales. Se lee sólo de la consulta autoritativa, nunca del webhook.

### Aviso al responsable

- Nuevo tipo informativo `payment.online.approved` ("Pago online aprobado") en el catálogo de notificaciones, desactivable desde el portal como el de pago externo (D7).
- Mismo destinatario que en R5: responsables con vínculo vigente y correo verificado.

### Simulador

Al aprobar o rechazar desde `/simulador-pago`, el simulador genera una notificación firmada y la entrega al inbox, como haría Mercado Pago.

## Consistencia y seguridad

- `gateway_inbox` y `outbox` son tablas globales sin RLS: se reciben o despachan sin club. Guardan sólo identificadores técnicos; cada mensaje del outbox conserva club y disciplina y se lee con ese ámbito.
- La imputación sigue siendo única por checkout. Webhook duplicado, webhook y consulta del portal simultáneos, o webhook tardío sobre un checkout ya resuelto, terminan en un único pago.
- Las notificaciones de pagos externos de R5 siguen enviándose en proceso después del commit. Pasarlas al outbox queda para el corte del proveedor real de correo.

## Evidencia

`OnlineCheckoutTests.SignedWebhooksAndSweepSettleWithoutGuardianPollingAndNotifyOnce`:

- Aprobación sólo por webhook, sin consultas del responsable; reenvío del mismo aviso sin duplicado.
- Rechazo de firma alterada, de `x-request-id` distinto, de `data.id` adulterado y de proveedor desconocido.
- Pasarela caída: reintento con espera y aplicación posterior.
- Barrido que detecta un rechazo sin webhook.
- Pago ajeno ignorado.
- Un aviso al responsable por pago aprobado, sin repetirse en ciclos siguientes.

## Pendiente

- R6.3–R6.4: cuenta receptora OAuth y adaptador de Mercado Pago con credenciales de prueba (E14). Ahí se verifica el manifiesto de firma contra el sandbox.
- R6.5: los eventos `Failed` y las fallas repetidas de consulta alimentan la disponibilidad e incidentes de la conexión.
