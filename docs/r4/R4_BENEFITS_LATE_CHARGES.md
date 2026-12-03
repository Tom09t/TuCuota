# R4.2 — Beneficios, gracia y recargos por mora

**Estado:** implementado; pendiente de revisión y aprobación

## Alcance

El segundo corte de R4 incorpora los beneficios económicos por inscripción (importe fijo, descuento porcentual y beca reutilizable), la política versionada de mora por disciplina y el cálculo del importe a pagar con recargo separado. No incorpora pagos, recargos efectivamente cobrados, liquidaciones ni política comercial.

## Parámetros aprobados

- **Recargo progresivo (pendiente de SPEC-003, aprobado por Tomi el 2026-12-02):** se aplica únicamente el porcentaje del tramo alcanzado; los tramos no se acumulan. Los días de cada tramo se cuentan desde el vencimiento y el recargo comienza al día siguiente del último día de gracia. Cuando un beneficio recalcula la cuota actual impaga, el porcentaje del tramo se recalcula sobre el nuevo importe.
- Se mantienen los parámetros de R4.1: `ARS`, `numeric(19,2)`, redondeo `AwayFromZero` y fecha civil `America/Argentina/Buenos_Aires`.

## Decisiones de implementación

Estas decisiones no cambian requisitos; se registran para revisión:

- Porcentajes con hasta cuatro decimales, mayores que 0 y como máximo 100. Un descuento del 100 % produce una cuota de importe 0.
- Los períodos de beneficio son meses (`yyyy-mm-01`). Un beneficio no puede comenzar antes del mes actual. Comenzar en el mes actual es la elección explícita de recalcular la cuota impaga de ese mes; comenzar en el mes siguiente deja intacta la cuota existente.
- El reemplazo exige `confirmed = true`; el beneficio anterior finaliza en el mes previo al inicio del nuevo, o queda `Cancelled` si nunca llegó a regir antes. Ambos conservan sus referencias cruzadas.
- Finalizar un beneficio no puede afectar meses anteriores al actual ni extender su vigencia.
- Una beca con asignaciones vigentes o futuras no puede desactivarse.
- Cambiar las reglas de una beca crea una versión nueva. Con `CurrentBeneficiaries`, las asignaciones activas pasan a la nueva versión y la usan desde la próxima cuota generada; con `NewAssignmentsOnly`, sólo la usan las asignaciones nuevas. Las cuotas ya generadas conservan la versión usada.
- La modalidad fija suma el importe una sola vez después de la gracia.

## Evidencia implementada

- Tablas `scholarship_types`, `scholarship_rule_versions`, `enrollment_benefits`, `fee_amount_adjustments` y `late_charge_policy_versions` con EF filters, RLS forzada y concesiones mínimas. Versiones de reglas, ajustes y políticas son append-only por trigger.
- Cada cuota guarda snapshot del beneficio aplicado (modalidad, valor efectivo y versión de beca) y de la política de mora vigente al generarse (modalidad, valores, tramos y gracia). El importe a pagar se reconstruye desde esa evidencia.
- El recálculo del mes actual registra importe y recargo anteriores y nuevos, beneficio anterior y nuevo, motivo y responsable, además del evento de auditoría.
- Serialización por inscripción (`pg_advisory_xact_lock`) para impedir beneficios superpuestos concurrentes, y control de versión optimista en beneficios, becas, cuotas y política.
- API autorizada: el administrador de disciplina modifica; el delegado general consulta; el superadministrador opera por rutas explícitas de club y disciplina. Antiforgery en toda escritura.
- `GET /api/billing/fees/amount-due` devuelve importe de cuota, recargo separado, días de atraso, gracia y total a una fecha (`asOf`, por defecto hoy).
- OpenAPI, cliente TypeScript y panel mínimo de beneficios y mora sincronizados.

## Trazabilidad

| Criterio | Evidencia |
|---|---|
| `AC-003-02`–`08` | `BillingBenefitTests`, `BillingCalculationTests`, prueba API en `SportsRegistryTests` |
| `AC-003-13`–`17` | `BillingCalculationTests`, `BillingBenefitTests`, prueba API |
| `AC-003-18` | prueba API: delegado rechazado en escrituras y con lectura; superadministrador por ruta global |
| `AC-003-09` | la generación aplica beneficios vigentes (`BillingBenefitTests`) |

## Pendiente para cerrar ACCEPTANCE-003

- "Cuota pagada" (`AC-003-06`) sólo puede demostrarse con pagos (R5); hoy toda cuota es `Pending` y el recálculo exige ese estado.
- Auditoría de recargos efectivamente cobrados: depende del registro de pagos (R5).
- `AC-003-11` y `AC-003-12` siguen cubiertos por R4.1.
