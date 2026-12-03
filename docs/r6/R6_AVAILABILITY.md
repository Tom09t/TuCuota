# R6.5 — Disponibilidad del cobro online y bloqueos

**Estado:** implementado; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md`; continúa `R6_ACCOUNTS.md` y `R6_MERCADOPAGO.md`
**Especificación:** `SPEC-018` / `ACCEPTANCE-018`
**Decisión:** E7 aprobada por Tomi el 2026-12-03 (verificación cada 15 minutos; 3 fallas temporales consecutivas suspenden; la primera verificación exitosa reactiva).

## Alcance

Cada disciplina cobra online sólo si su cuenta receptora está vigente **y funcionando**, y si el proveedor no tiene un bloqueo operativo global. Cuando no puede cobrar, las cuotas siguen visibles en el portal y se pueden registrar pagos en el club. Los checkouts iniciados antes siguen su curso y se concilian igual. Sin dinero real (DEC-170).

## Estado de una conexión

La vigencia (R6.3: `Active`, `Replaced`, `Revoked`, `Expired`) y el funcionamiento son ejes separados. Una conexión vigente tiene además:

| Funcionamiento | Cuándo | Cobra |
|---|---|---|
| `Operational` | Verificación exitosa | Sí |
| `Suspended` | `FailureThreshold` fallas temporales consecutivas (por defecto 3) | No |
| `Blocked` | La cuenta no puede cobrar (cuenta inactiva, venta no permitida, cuenta real con la guarda DEC-170) | No |

- La **autorización revocada** termina la conexión como en R6.3 (`Revoked`); hace falta vincular de nuevo.
- La **primera verificación exitosa** devuelve una conexión `Suspended` o `Blocked` a `Operational` (AC-018-08). Recuperarse no reintenta ni genera cobros.
- Un **error aislado** sólo suma al contador; nunca desconecta (AC-018-06).
- Cuentan como fallas temporales las verificaciones sin respuesta y los errores reales al crear un pago (AC-018-05).
- Se avisa por correo a los administradores de la disciplina y al superadministrador **sólo en cada cambio** de funcionamiento, sin repetir avisos mientras el estado se mantiene. Cada cambio queda auditado.

## Verificación

- La hace el procesador de pasarela (el mismo de webhooks, barrido y renovación), después de renovar tokens.
- Una cuenta se verifica cuando nunca se verificó, cuando pasó el intervalo del proveedor, o cuando cambió la configuración del proveedor después de su última verificación.
- Con Mercado Pago consulta `GET /users/me` con el token de la cuenta: `site_status` y `status.sell.allow`. **No crea órdenes ni pagos.** Comprobado contra el sandbox el 2026-12-03 (la cuenta de prueba devuelve `site_status=active` y `sell.allow=true`).
- `401`/`403` = autorización revocada; `429`, `5xx`, tiempo agotado = falla temporal.

## Proveedor: catálogo y bloqueo global (superadministrador)

`GET` y `PUT /api/payments/providers/current`. Cada cambio es una versión nueva, inmutable, con motivo, responsable y fecha (la historia es la auditoría).

| Parámetro | Valores | Efecto |
|---|---|---|
| Catálogo | habilitado / deshabilitado | Deshabilitado impide nuevas vinculaciones; las vigentes siguen |
| Bloqueo `Commercial` | — | Impide nuevas vinculaciones; las cuentas vigentes siguen cobrando (AC-018-12) |
| Bloqueo `Operational` | — | Detiene de inmediato los nuevos cobros de todas las disciplinas del proveedor (AC-018-13). Ninguna verificación exitosa lo levanta (AC-018-14) |
| Intervalo de verificación | 5 a 1440 minutos (15 por defecto) | Rige desde la siguiente verificación |
| Umbral de fallas | 1 a 10 (3 por defecto) | Fallas temporales consecutivas para suspender |

**Reactivación:** sólo cuando el superadministrador quita un bloqueo operativo. Desde ese momento cada cuenta debe verificarse otra vez antes de volver a cobrar; las válidas reanudan y las demás quedan bloqueadas y monitoreadas (AC-018-15/16). No genera cobros (AC-018-17).

## Qué ve cada uno

- **Responsable (portal):** si la disciplina no puede cobrar, el detalle previo lo indica ("pausados momentáneamente") y ofrece pagar en el club. Crear el pago responde `422` con `gateway_connection_suspended`, `gateway_connection_validating` o `gateway_provider_blocked`.
- **Administrador de la disciplina:** estado de la cuenta, última verificación y el motivo por el que no cobra. Si el proveedor no admite vinculaciones, no se ofrece vincular (`409 provider_not_available`).
- **Superadministrador:** sección "Proveedor de pagos online" con la configuración y su historia.

## Evidencia

- `OnlineCheckoutTests.ConnectionsAreMonitoredPerDisciplineAndGlobalBlocksNeedExplicitReactivation`: verificación por intervalo; error aislado sin desconexión; suspensión a la tercera falla con un aviso por transición; portal y checkout pausados con la cuota visible; reactivación con aviso; bloqueo de una disciplina sin afectar a otra; límites y permisos de la configuración; bloqueo comercial y operativo; checkout previo conciliado durante el bloqueo; reactivación con validación individual y recuperación parcial; ningún cobro nuevo; historia inmutable.
- `MercadoPagoGatewayTests.ChecksSellerWithoutChargingAndClassifiesFailures` y `SellerCheckSeparatesRevokedAuthorizationFromTemporaryFailures`.

## Pendiente

- Aviso oficial de desvinculación de Mercado Pago (`mp-connect`) como disparador inmediato, además de la verificación periódica: requiere el entorno publicado (R6.8).
- Agrupamiento de incidentes (E13) y conteo de pagos externos para mínimos durante una interrupción (AC-018-03, R6.7).
- Catálogo con más de un proveedor: hoy cada entorno opera un único proveedor configurado (inicial: Mercado Pago, E7).
