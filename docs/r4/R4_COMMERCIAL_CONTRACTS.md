# R4.3a — Contratos comerciales, renovaciones, gracia y alertas

**Estado:** implementado; pendiente de revisión y aprobación

## Alcance

Primera parte de la política comercial: contrato por responsable (club completo o disciplina independiente), versiones, cambio de condiciones del mes en curso, gracia comercial, renovaciones con borrador, confirmación, edición y cancelación programada, continuidad temporal y alertas internas. El cierre mensual, el contador de pagos, las liquidaciones y su revisión, la suspensión y la regularización quedan para R4.3b.

## Definiciones aplicadas pendientes de aprobación

Se implementaron con la propuesta enviada a Tomi el 2026-12-02. Se ajustan si la aprobación funcional las cambia:

- **Anticipación insuficiente (SPEC-007):** se genera sólo la alerta del plazo más corto ya alcanzado y luego continúan las restantes.
- **Zona y hora (SPEC-007):** `America/Argentina/Buenos_Aires`. Las versiones rigen desde el día 1 de su mes y las alertas se procesan diariamente a las 03:00 con Quartz persistente.

## Decisiones de implementación

- Un contrato por responsable: índice único por club y disciplina (con disciplina nula para el club).
- La versión vigente de un mes es la confirmada con el inicio más reciente no posterior a ese mes. Por eso, sin decisión, un contrato vencido mantiene sus condiciones, conteo y mínimos (`AC-007-02`), y una renovación entra en vigencia sola al comenzar su mes (`AC-007-07`).
- Una renovación sólo puede confirmarse para un mes futuro, posterior a la finalización de la versión vigente, y no puede coexistir con otra renovación programada (`AC-007-05`).
- Los cambios de mínimo, importe o modalidad modifican la versión vigente y rigen el mes en curso completo. El historial `contract_changes` conserva valores anterior y nuevo, fecha y superadministrador.
- Si se acorta la gracia y deja de cubrir el mes en curso, ese mes queda registrado en `grace_exempt_months` y permanece exento sin trasladar la penalización (`AC-006-13`, CON-021).
- La continuidad sólo se autoriza para contratos vencidos y puede extenderse. Las alertas son informativas, se resuelven solas cuando cambia la situación y conservan su registro.

## Evidencia implementada

- Módulo `Commercial` con esquema `commercial`, RLS forzada por club, triggers append-only en historial, exenciones y auditoría, y concesiones mínimas.
- API sólo para superadministrador bajo `/api/clubs/{clubId}/commercial`, con antiforgery y control de versión optimista.
- Job diario `commercial-alerts` en el Worker.
- OpenAPI, cliente TypeScript y centro comercial mínimo en el panel del superadministrador.

## Trazabilidad

| Criterio | Evidencia |
|---|---|
| `AC-005-01`, `AC-005-02` | prueba API `OnlySuperadministratorManagesCommercialContracts` |
| `AC-006-06`–`08`, `AC-006-10`, `AC-006-12`–`15` | `CommercialContractTests` (configuración y exención; el efecto sobre el cargo se demuestra en R4.3b) |
| `AC-007-01`–`16` | `CommercialContractTests` y prueba API |
