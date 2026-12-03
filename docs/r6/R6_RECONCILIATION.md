# R6.7 — Conciliación esencial y alertas

**Estado:** implementado; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md`; continúa `R6_UNCERTAIN_EVIDENCE.md`
**Especificación:** `SPEC-009` / `ACCEPTANCE-009`, `SPEC-010` / `ACCEPTANCE-010`, `SPEC-014` / `ACCEPTANCE-014` (incidentes) y `SPEC-008` (tablero online)
**Decisiones:** E11, E12 y E13 aprobadas por Tomi el 2026-12-03.

## Qué se concilia

Cada pago online aprobado tiene ahora una **liquidación** separada del pago (AC-009-01): `Pendiente de liquidar`, `Liquidado`, `No informado por la pasarela` o `Devuelto o contracargado`. Conciliar consulta a la pasarela y compara (AC-009-02):

| Situación | Diferencia |
|---|---|
| La pasarela cobró un importe distinto del que pagó el responsable, o liquidó un cargo de servicio distinto del 5% esperado | Importe distinto |
| La pasarela no informa el cobro | Operación faltante |
| Pasó la fecha de liberación y el dinero sigue pendiente | Liquidación demorada |
| Devolución o contracargo posterior a la aprobación | Devolución o contracargo |
| R6.6: cobro informado después de liberar un pago incierto | Cobro posterior a la liberación |

Cada diferencia identifica operación, club, disciplina y destinatario (la cuenta receptora) con importes esperado, liquidado y diferencia (AC-009-03). **Nunca se modifica el pago original ni las cuotas** (AC-009-09).

**Mercado Pago (verificado en el sandbox el 2026-12-03):** la orden no informa la liquidación; el adaptador busca el pago por `external_reference` en `/v1/payments/search` con el token de la cuenta receptora y lee `money_release_status`, `money_release_date`, `fee_details` (costo `mercadopago_fee` y cargo `application_fee`) y `transaction_details.net_received_amount`.

## Ejecuciones (SPEC-010, E12)

- **Automática:** a las 06:00 de Buenos Aires (configurable por el superadministrador: cada 6, 12 o 24 h desde las 06:00). Cada horario se reserva una sola vez aunque haya varias instancias.
- **Manual:** el administrador de la disciplina concilia todas las pendientes, un rango de fechas (hasta 92 días) o una operación; una operación de otra disciplina se rechaza (AC-010-11). El superadministrador puede hacerlo en cualquier club o disciplina. El delegado sólo consulta (AC-010-12).
- **Sin concurrencia incompatible ni duplicados:** un bloqueo asesor de PostgreSQL por disciplina impide dos ejecuciones a la vez (la manual recibe `409 reconciliation_in_progress`). Es más estricto que "rangos solapados" de E12: bloquea toda ejecución sobre la misma disciplina. Un índice único garantiza una sola diferencia abierta por operación y tipo, y una situación ya resuelta no vuelve a abrirse sola (AC-010-14).
- **Pasarela caída:** la operación queda con el error y se reconsulta en la próxima ejecución; no cambia ningún estado (AC-010-07).
- Cada ejecución registra quién, cuándo, alcance, parámetros, resultado, conteos y errores, con el detalle por operación (AC-010-06/13). Una ejecución manual no cambia la frecuencia automática.

## Revisión y resolución (SPEC-009, E11)

`Detectada → En revisión → Resuelta`. Sólo el administrador de la disciplina toma en revisión y resuelve, eligiendo un **tipo activo** del catálogo y un **motivo** (AC-009-06/07); los comprobantes son opcionales y en este corte no se adjuntan (AC-009-08). La resolución guarda nombre y descripción del tipo, así que cambios posteriores del catálogo no reescriben la historia (AC-009-13). La base impide modificar o borrar una resuelta.

Si la última consulta ya no observa la situación (por ejemplo, el dinero se liberó), la diferencia queda marcada como "ya no observada" pero **no se resuelve sola**: resolver exige tipo, motivo y responsable.

**Reapertura:** sólo el superadministrador, con motivo (mínimo 10 caracteres). Crea un registro nuevo `Detectada` vinculado al anterior, que queda resuelto e intacto.

**Catálogo global:** el superadministrador crea, renombra, activa y desactiva tipos (no se borran); cada cambio guarda usuario, fecha y valores anterior y nuevo (AC-009-11/12). Tipos iniciales: costo de pasarela distinto al previsto, liquidación acreditada fuera de plazo, devolución o contracargo, error de la pasarela confirmado por soporte, otro.

## Alertas e incidentes (SPEC-010, SPEC-014, E12, E13)

- **Plazo global** de 3 días calendario (1 a 30, configurable por el superadministrador, con historia), evaluado en el calendario de Buenos Aires desde la detección.
- Al vencer, la diferencia se marca **una sola vez** y se agrupa en un **incidente** por tipo + disciplina + proveedor (E13), con una **notificación interna** por destinatario: administradores de la disciplina y superadministradores. **Sin correo** (AC-010-03/04).
- Al resolverse todas las diferencias vencidas de la disciplina, el incidente se resuelve solo: sus notificaciones salen de la vista activa y quedan en el historial; leído y resuelto son independientes (AC-010-05, AC-014-10/11).
- También son incidentes: la **conciliación sin respuesta de la pasarela** (se resuelve con la primera ejecución que vuelve a consultar) y la **cuenta receptora suspendida o bloqueada** de R6.5 (se resuelve con la verificación exitosa). El superadministrador puede resolver un incidente a mano, con una nota.
- Nuevas ocurrencias del mismo incidente actualizan texto y contador sin duplicar notificaciones (AC-014-07/08).

## Tablero (SPEC-008, AC-009-04)

Para los pagos online: **aprobado** (lo que pagaron los responsables), **liquidado** en la cuenta de la disciplina, **pendiente de liquidar**, **cargo de servicio** (comisión de TuCuota, que paga el responsable además de la cuota según E2) y **costo de pasarela** informado (con cuántos pagos faltan informar). El **neto** pasa a ser lo cobrado menos el costo de pasarela disponible: el cargo de servicio no se descuenta porque no sale de la recaudación de la disciplina (E2). Sin pagos online, comisión y costo siguen como no disponibles.

## Superficie

| Quién | Ruta |
|---|---|
| Administrador y delegado (lectura) | `GET /api/reconciliation/settlements`, `/differences`, `/runs`, `/runs/{id}/items`, `/resolution-types` |
| Administrador de la disciplina | `POST /api/reconciliation/runs`, `POST /api/reconciliation/differences/{id}/review`, `/resolve` |
| Superadministrador | `GET /api/admin/reconciliation/{club}/settlements`, `/differences`, `/runs`; `POST /api/admin/reconciliation/{club}/runs`; `POST …/{club}/differences/{id}/reopen`; `GET/POST/PUT /api/admin/reconciliation/resolution-types`; `GET …/resolution-types/changes`; `GET/PUT /api/admin/reconciliation/settings`; `POST …/{club}/incidents/{id}/resolve` |
| Cualquier administrador | `GET /api/notifications/internal`, `POST /api/notifications/internal/{id}/read` |

Persistencia: esquema `reconciliation` (módulo Reconciliation; liquidaciones, diferencias, ejecuciones y su detalle, horarios, configuración, catálogo y auditoría) y tablas `notifications.incidents` / `notifications.internal_notifications`, con RLS forzada por club y disciplina y triggers que impiden borrar o reescribir historia.

## Evidencia de pruebas

- `OnlineCheckoutTests.ReconciliationComparesSettlementsWithoutTouchingPaymentsAndAlertsOncePerIncident` (PostgreSQL real + simulador): liquidación separada del pago; importe distinto, faltante y demorada; ámbitos de administrador, delegado y superadministrador; operación ajena rechazada; reconsulta sin duplicados; concurrencia bloqueada; pasarela caída con incidente y recuperación; revisión, tipo activo y motivo obligatorios; catálogo con historia; resolución histórica intacta; reapertura sólo del superadministrador; ejecución automática única por horario; alerta única a los 3 días sin correo y su resolución; tablero aprobado vs. liquidado.
- `MercadoPagoGatewayTests.ReadsSettlementFromPaymentsSearchWithSellerToken`: respuestas con la forma real del sandbox.

## Pendiente

- Adjuntar comprobantes a una resolución de conciliación (opcional según SPEC-009): reutiliza el repositorio de evidencia de R6.6 en un corte posterior.
- Búsqueda y filtros avanzados del historial de notificaciones (SPEC-014): hoy se listan los activos o todos, del más reciente al más antiguo.
- Verificar con una cuenta vinculada por OAuth que `application_fee` aparece en `fee_details` (R6.8, entorno publicado).
