# R5.5 + R5.6 — Notificaciones mínimas y reversión controlada

**Estado:** implementado; pendiente de revisión y aprobación
**Decisiones aplicadas:** D4 y D7, aprobadas por Tomi el 2026-12-03 (y D2/D3 para el canal)

## R5.6 — Reversión de un pago externo (D4)

- `POST /api/payments/{id}/reverse` (administrador de la disciplina del pago) y `POST /api/clubs/{clubId}/disciplines/{disciplineId}/payments/{id}/reverse` (superadministrador, ruta global explícita). Cuerpo: `{ "reason": "…" }`, de 3 a 500 caracteres.
- Sólo pagos de origen externo y sólo dentro del mismo mes calendario (Buenos Aires) en que se registró el pago. Fuera de ese mes: `422 reversal_window_closed`.
- Un pago se revierte una sola vez (`409 payment_already_reversed`). El delegado no revierte (`403`); otra disciplina no lo ve (`404`).
- En una sola transacción (ADR-0010):
  - Payments inserta `payments.reversals` (append-only, RLS) y audita `payment.external.reversed`. El pago y sus imputaciones no se modifican.
  - Billing devuelve cada cuota a `Pending`, limpia la liquidación, incrementa la versión y audita `fee.settlement.reversed` con valores anterior y nuevo.
- La base sólo admite ese cambio sobre una cuota pagada. El trigger `billing.protect_settled_fee` exige que la transacción declare la liquidación que revierte (`app.fee_reversal`) y que no cambie ningún otro dato de la cuota.
- La cuota reabierta se puede volver a cobrar. El índice único de imputaciones por cuota se reemplazó por el trigger `payments.ensure_single_active_allocation`, que admite una nueva imputación sólo si las anteriores son de pagos revertidos.
- Lecturas: `GET /api/payments` muestra el pago con estado `Reversed` y el detalle de la reversión. El tablero financiero deja de contar el pago revertido como recaudación.
- Pantalla: botón "Revertir" en el historial de pagos, sólo para pagos externos del mes, con motivo obligatorio.

## R5.5 — Notificaciones mínimas (D7)

Catálogo inicial (`NotificationCatalog`, módulo Notifications):

| Tipo | Criticidad | Se puede desactivar | Destinatarios |
|---|---|---|---|
| `guardian.access-code` | Crítica | No | El responsable que pidió el código |
| `payment.external.registered` | Informativa | Sí, desde el portal | Responsables con vínculo vigente y correo verificado de los jugadores del pago |

- Canal: sólo correo (D3). Sin proveedor configurado, los correos van al buzón de prueba, que el delegado y el superadministrador ven en la pantalla de administración (Development o `TuCuota:Portal:UseTestMailbox=true`). En cualquier otro entorno no se entregan y queda un warning. El envío real se integra antes de Producción.
- Cada intento queda en `notifications.deliveries` (append-only, RLS por club): tipo, destinatario enmascarado, canal y estado `Delivered`, `NotDelivered` o `SkippedByPreference`. No se guarda el contenido, así que el código de acceso nunca se persiste.
- Las preferencias viven en `notifications.preferences`. Sin fila, el tipo está activo. `GET/PUT /api/portal/notification-preferences`; intentar desactivar el código de acceso responde `422 critical_notification`.
- La notificación se procesa después del commit de la operación que la origina. Si falla, se registra en el log y no revierte el pago ni el pedido de código.

## Evidencia

- `PaymentReversalTests.ReversalReopensFeesKeepsHistoryAndOnlyAuthorizedActorsWithinTheMonth`
- `GuardianPortalTests.MinimalNotificationsRespectCatalogVerificationAndPreferences`
- `PostgreSqlIsolationTests.NotificationDeliveriesAndPreferencesAreIsolatedByPostgreSqlRls`
