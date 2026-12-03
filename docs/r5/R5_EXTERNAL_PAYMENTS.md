# R5.1 — Pagos externos

**Estado:** implementado; pendiente de revisión y aprobación  
**Depende de:** R4 completo (PR #31, rama `claude/project-thread-dcqr6l`)

## Alcance

Primer corte de R5. Un administrador de disciplina registra un pago externo (efectivo, transferencia u otro medio) que cancela una o varias cuotas completas de su disciplina. No incorpora pasarela, comprobantes adjuntos, reversiones ni portal del responsable.

## Comportamiento implementado

- `POST /api/payments/external` (administrador de disciplina, antiforgery, encabezado `Idempotency-Key`).
- `GET /api/payments` (administrador de disciplina y delegado): historial con origen, medio, fecha, responsable e imputaciones por cuota.
- `FeeResponse` informa `SettledAt` y `SettlementOrigin`.
- Selección libre de cuotas pendientes, sin orden cronológico; varias cuotas en una operación conservan su identidad mediante una imputación por cuota.
- El importe exigible de cada cuota se calcula a la fecha de pago (`paidOn`) con `LateChargeCalculator` y la política de mora histórica de la cuota, el mismo cálculo que `GET /api/billing/fees/amount-due?asOf=`. Cada imputación guarda importe de cuota, recargo cobrado y total.
- El importe debe coincidir exactamente con la suma de los importes exigibles. Un importe menor se rechaza (`partial_payment_rejected`) y uno mayor también (`amount_exceeds_selected_fees`); las cuotas no cambian.
- Fecha de pago obligatoria, no futura según `America/Argentina/Buenos_Aires`.
- Idempotencia por club, disciplina y clave: misma clave y contenido devuelve el pago existente; con contenido distinto responde `409 idempotency_key_reused`.
- Una cuota pagada no admite una segunda imputación (`409 fee_not_pending`).

## Consistencia y seguridad

- Billing sigue siendo el único dueño del estado de la cuota: `FeeSettlementService` bloquea (`FOR UPDATE`) y cancela las cuotas; Payments crea pago, imputaciones y auditoría.
- Ambos contextos comparten conexión y transacción con un único commit (ADR-0010). La cancelación verifica e incrementa el token `Version` de la cuota.
- Los pagos externos de cuotas no invocan `SettlementService.RecordGatewayPaymentAsync`, por lo que no alimentan el contador comercial (AC-005-08).
- Las rutas viven bajo `/api/payments`, fuera de los prefijos de `CommercialSuspensionGuard`, por lo que el registro sigue permitido durante una suspensión comercial (AC-005-15).
- Esquema `payments` con filtros EF, RLS forzada, unicidad de imputación por cuota y triggers append-only.
- `billing.fees` rechaza cualquier cambio sobre una cuota pagada hasta que exista una reversión controlada aprobada.
- Auditoría transaccional `payment.external.registered` (Payments) y `fee.settled` (Billing).

## Evidencia

- `ExternalPaymentTests`: AC-004-01, 02, 04, 07, 08, 09, 10, 11, 12; idempotencia y concurrencia (cuatro registros simultáneos sobre las mismas cuotas producen un único pago); recargo cobrado según la fecha de pago y cuota pagada inmutable (parte R5 de AC-003-06 y AC-003-13 según `R4_GATE_CORRECTION.md`).
- `PaymentsPersistenceTests`: aislamiento RLS por disciplina y pagos append-only con el rol de aplicación.

## Pendiente

- Comprobante adjunto (D8 de `R5_PLAN.md`).
- Registro por superadministrador (D9).
- Reversión controlada (D4).
- Prueba de punta a punta de AC-005-08 y AC-005-15 con contrato comercial y suspensión reales (hoy cubiertas por diseño, sin prueba dedicada).
- AC-005-17/18: revisión de regularizaciones contra pagos externos registrados.

La evidencia no completa `ACCEPTANCE-004`: AC-004-03, 05 y 06 dependen del portal y de R6.
