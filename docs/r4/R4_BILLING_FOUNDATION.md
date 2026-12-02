# R4.1 — Fundación de cuotas determinísticas

**Estado:** implementado; pendiente de revisión y aprobación

## Alcance aprobado

El primer corte de R4 configura calendario e importes base por disciplina y genera automáticamente cuotas mensuales auditables. No incorpora beneficios, mora, pagos, liquidaciones ni contratos comerciales.

## Parámetros aprobados

- Un día inexistente se materializa en el último día calendario del mes.
- Moneda inicial `ARS`, importes `numeric(19,2)` y redondeo monetario `AwayFromZero`.
- Zona `America/Argentina/Buenos_Aires`; procesamiento desde las 03:00 locales.
- Una inscripción posterior al día de generación comienza a generar el mes siguiente.
- El estado inicial es `Pending`; el vencimiento se deriva de la fecha civil.

## Evidencia implementada

- Configuración versionada de generación y vencimiento por disciplina.
- Versiones de importe por categoría; cambios posteriores al inicial rigen desde el mes siguiente.
- Cuotas con snapshot de categoría, versión de precio, importe, moneda y vencimiento.
- Unicidad por inscripción y período y ejecución idempotente por disciplina y período.
- Worker automático con Quartz persistente, coordinación en PostgreSQL, ejecución diaria a las 03:00 de Buenos Aires y sin endpoint de generación manual.
- Cada ejecución registra resultado y errores: `Completed`, `CompletedWithErrors` (`missing_category_price`, con las inscripciones sin precio en la auditoría) o `Failed` (tipo de excepción). Una ejecución `Failed` se reintenta en el próximo ciclo y un fallo no detiene las demás disciplinas.
- Si el Worker no corre el día de generación, el primer ciclo posterior del mismo mes recupera el período; la elegibilidad se evalúa al comienzo del día de generación.
- El día de vencimiento no puede ser anterior al día de generación; así ninguna cuota nace vencida, también cuando ambos días se materializan en el último día del mes.
- Una versión de importe programada para un mes futuro puede corregirse mientras ninguna cuota la referencie; la corrección se audita con importe anterior y nuevo.
- La vigencia de un cambio de importe se calcula con la fecha civil de la zona de la disciplina, no con la fecha UTC.
- EF filters, RLS forzada y auditoría append-only en el esquema `billing`.
- API autorizada: administrador de disciplina modifica; delegado consulta; superadministrador global opera mediante rutas explícitas por club y disciplina.
- OpenAPI, cliente TypeScript, frontend mínimo y pruebas unitarias, de persistencia e integración sincronizados.

## Trazabilidad parcial

- `AC-003-01`, `AC-003-09`–`12` y `AC-003-18`.
- Efecto económico de `AC-002-09` y preservación de cuotas de `AC-002-11`.
- CON-014, CON-015 y ADR-0006–ADR-0015.

La evidencia no completa `ACCEPTANCE-002`, `ACCEPTANCE-003` ni ninguna SPEC de R4. Beneficios, mora y la política comercial permanecen en cortes posteriores.
