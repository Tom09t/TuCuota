# R4.3b — Contador comercial, cierre mensual, liquidaciones, suspensión y regularización

**Estado:** implementado; pendiente de revisión y aprobación

## Alcance

Segunda parte de la política comercial (SPEC-005 y SPEC-006): contador de pagos computables, cierre mensual automático, liquidaciones con aprobación, ajuste o condonación, pago externo registrado por superadministrador, deuda vencida con alerta, suspensión limitada al responsable, reactivación con o sin regularización y regularización controlada de cuotas omitidas.

## Parámetros aprobados

Aprobados por Tomi el 2026-12-02 (pendientes 1 a 4 de SPEC-005/006/007):

1. **Vencimiento de liquidaciones:** 10 días corridos desde su aprobación. Impaga, pasa a *Vencida* al día siguiente y genera sólo una alerta; nunca suspende.
2. **Pago por pasarela de liquidaciones:** diferido a R6. En R4 sólo existe el pago externo registrado por el superadministrador.
3. **Condonación total:** estado *Condonada*, sin saldo exigible.
4. **Cierre mensual:** el día 1 a las 03:00 (`America/Argentina/Buenos_Aires`) con las condiciones vigentes en ese momento. Los cambios realizados hasta el último día del mes rigen para ese mes.

## Decisiones de implementación

- **Contador:** `counted_payments` es append-only y tiene índice único por cuota, por lo que una confirmación repetida no vuelve a contar (`AC-005-09`). El mes se determina por la fecha de confirmación en hora de Buenos Aires (`AC-005-07`). Cada cuota de una operación agrupada cuenta por separado (`AC-005-06`). El puerto `RecordGatewayPaymentAsync` es interno: lo alimentará la pasarela en R6. Los pagos externos de cuotas no lo invocan (`AC-005-08`).
- **Responsable:** una disciplina con contrato propio es responsable independiente; si no lo tiene, responde el contrato del club.
- **Cierre:** `monthly_closures` es append-only y conserva versión, mínimo, modalidad, importe, pagos computados, exención por gracia y cargo. Un cierre por contrato y mes. Sólo se genera liquidación si hay cargo.
- **Liquidación:** nace *Pendiente de aprobación* y no es cobrable hasta su decisión. Un trigger protege el importe original y el cálculo. Ajuste y condonación exigen justificación de 3 a 500 caracteres. Las decisiones y los pagos usan control de versión optimista.
- **Suspensión:** bloquea con `423 commercial_suspension` toda escritura bajo `/api/sports` y `/api/billing` del responsable suspendido, y el Worker omite su generación. Las consultas (GET) siguen disponibles y las demás disciplinas no se ven afectadas.
- **Regularización:** al reactivar con regularización se habilitan los meses completos desde la suspensión hasta el mes anterior a la reactivación. El administrador de la disciplina prepara una propuesta en borrador (no cobrable), revisa vencimientos y excluye jugadores que pagaron externamente (con motivo), y confirma explícitamente. Al confirmar se publican cuotas con el precio, beneficio y política de mora de cada período, sin duplicar cuotas existentes. La generación vigente continúa en paralelo.

## Evidencia implementada

- Migraciones `AddR4CommercialSettlements` (Commercial) y `AddR4FeeRegularization` (Billing) con RLS forzada, triggers append-only y concesiones mínimas.
- API de superadministrador para liquidaciones, decisión, pago externo, cierres, suspensión y reactivación. API de consulta propia `GET /api/commercial/settlements`. API de regularización `/api/billing/regularizations`.
- Job diario `commercial-alerts` ampliado con cierre mensual y procesamiento de vencidas.
- OpenAPI, cliente TypeScript y paneles mínimos de liquidaciones, suspensión y regularización.

## Trazabilidad

| Criterio | Evidencia |
|---|---|
| `AC-005-03`–`05`, `AC-005-10`–`13` | `CommercialSettlementTests` |
| `AC-005-06`, `07`, `09` | `CommercialSettlementTests` sobre el puerto interno (falta la confirmación real de pasarela: R6) |
| `AC-005-08` | por construcción: los pagos externos no alimentan el contador (verificación de punta a punta con R5) |
| `AC-005-14`, `16` | `CommercialSettlementTests` y prueba API `SuspensionBlocksOperationAndRegularizationPublishesReviewedFees` |
| `AC-005-15` | prueba API (consultas permitidas, escrituras bloqueadas); el pago de cuotas anteriores durante la suspensión depende de R5 |
| `AC-005-17`–`19` | prueba API (borrador no cobrable, exclusión con motivo, vencimiento ajustado, confirmación sin duplicados, generación en paralelo) |
| `AC-006-01`–`04`, `06`, `09`–`11` | `CommercialSettlementTests` |
| `AC-006-05` | prueba API (consulta propia aislada; ruta global rechazada para el administrador) |

Véase `docs/roadmap/R4_GATE_CORRECTION.md` para los criterios que dependen de R5 y R6.
