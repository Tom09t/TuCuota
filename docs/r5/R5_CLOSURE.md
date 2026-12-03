# R5 — Cierre: portal del responsable, pagos externos y lectura financiera básica

**Estado técnico:** verificado en la rama del PR de R5.5–R5.7
**Formalización:** pendiente de revisión y fusión por Tomi
**Fecha:** 2026-12-03

## Resultado

El circuito operativo padrón → cuota → consulta → pago externo → reporte funciona de punta a punta sin pasarela real, con datos ficticios y sin Producción (DEC-170). La prueba `GuardianPortalTests.R5ClosureFlowFromRosterToFeeToPortalToExternalPaymentToReport` lo recorre completo:

1. El administrador de disciplina crea categoría e inscripción.
2. Se configura calendario e importe y el proceso automático genera la cuota.
3. El administrador vincula a la responsable; ella ingresa al portal con DNI + código, ve su deuda y el detalle previo.
4. El club registra el pago externo; la responsable recibe el aviso y ve la cuota pagada.
5. El tablero de la disciplina y el consolidado del delegado muestran la recaudación externa, separada de la online.
6. Una reversión reabre la deuda, retira la recaudación y conserva la historia.

## Cortes

| Corte | Documento | PR |
|---|---|---|
| R5.1 Pagos externos | `R5_EXTERNAL_PAYMENTS.md` | #32 |
| R5.4 Lectura financiera básica | `R5_FINANCIAL_DASHBOARD.md` | #32 |
| R5.2 Vínculos responsable–jugador | `R5_GUARDIAN_PORTAL.md` | #34 |
| R5.3 Portal del responsable | `R5_GUARDIAN_PORTAL.md` | #34 |
| R5.5 Notificaciones mínimas | `R5_REVERSAL_AND_NOTIFICATIONS.md` | este PR |
| R5.6 Reversión controlada | `R5_REVERSAL_AND_NOTIFICATIONS.md` | este PR |
| R5.7 Cierre | este documento | este PR |

## Decisiones

Aprobadas por Tomi el 2026-12-03: D1, D2, D3, D4, D5 y D7.

Siguen abiertas y no se resolvieron por presunción:

- **D6** Exportaciones Excel/PDF: diferidas; R5 entrega consulta en pantalla.
- **D8** Comprobante adjunto del pago externo: diferido hasta tener storage privado (ADR-0016).
- **D9** Registro de pagos externos por el superadministrador (RN-0329): sin ruta hasta confirmar que sigue vigente. La reversión sí tiene ruta de superadministrador porque D4 lo aprueba.

## Estado de aceptación

- `ACCEPTANCE-016`: AC-016-01 a 16 con evidencia automatizada (`GuardianPortalTests`, RLS en `PostgreSqlIsolationTests`).
- `ACCEPTANCE-004`: AC-004-01 a 04 y 07 a 12 con evidencia (`ExternalPaymentTests`, portal); los criterios de pago online quedan para R6.
- `ACCEPTANCE-008`: AC-008-03 a 06, 08 (online en cero hasta R6) y 10 (`FinancialDashboardTests`, reversión).
- `SPEC-013`: catálogo mínimo de D7; el resto del catálogo y los canales adicionales quedan fuera de R5.

## Pendientes antes de Producción (no bloquean el gate técnico de R5)

- Proveedor real de correo en lugar del buzón de prueba, y `TuCuota:Portal:SecretKey` configurada como secreto.
- Rutas de superadministrador para gestionar vínculos y edición de un vínculo existente (hoy: revocar y crear).
- Las notificaciones se procesan en el proceso de la API después del commit; un outbox con reintentos en el Worker queda para el corte que integre el proveedor real.

## Verificación

- `dotnet test TuCuota.slnx`: 5 pruebas de arquitectura y 72 de integración con PostgreSQL real, todas en verde.
- Cliente OpenAPI regenerado; `npm run typecheck` y `npm run build` sin errores.

## Para iniciar R6

Partir de `main` con este PR fusionado y leer `AGENTS.md`, este documento, `ROADMAP-v1` (R6) y las especificaciones de pago online. El punto de integración es `FeeSettlementService.LockPendingAsync`/`SettleAsync` con origen `Gateway`; Reporting ya separa recaudación online y deja comisión y costo de pasarela como no disponibles.
