# R3 — Cierre del alcance propio y traspaso a R4

**Estado técnico:** verificado

**Formalización:** pendiente de CI y fusión del PR de cierre

**Fecha:** 2026-12-02

## Resultado

R3 completó su alcance propio mediante cinco cortes verticales. La solución dispone de identidad global por DNI, fichas independientes por club, categorías por disciplina, inscripciones con ciclo de vida e historial, participaciones ocasionales e importación Excel con previsualización, clasificación, exclusión, aprobación, idempotencia, concurrencia controlada y auditoría.

La implementación mantiene autorización en backend, aislamiento mediante filtros EF y RLS forzada, transacciones para las mutaciones y contratos OpenAPI consumidos por el frontend administrativo.

## Cortes integrados

1. R3.1 — Fundación del padrón deportivo.
2. R3.2 — Ciclo de vida del padrón deportivo.
3. R3.3 — Participaciones ocasionales.
4. R3.4 — Carga y previsualización de importación deportiva.
5. R3.5 — Revisión y confirmación de importación deportiva.

## Evidencia acumulada

- Alta individual con datos obligatorios y opcionales.
- Identidad global reutilizada entre clubes sin compartir fichas.
- Inscripciones y categorías independientes por club y disciplina.
- Rechazo de duplicados y asociaciones fuera del ámbito.
- Modificación aislada de ficha, cambio de categoría con historial y bajas lógicas disciplinarias.
- Participación ocasional sin crear inscripción ni cuota adicional.
- Delegado consolidado en modo lectura y mutaciones rechazadas por backend.
- Importación `.xlsx` defensiva con filas válidas, duplicadas y erróneas.
- Revisión, exclusión y confirmación autorizadas, auditadas e idempotentes.
- Revalidación de datos y bloqueo transaccional ante confirmaciones concurrentes.
- Aislamiento negativo en API, EF y PostgreSQL RLS.

## Estado de aceptación

- Demostrados dentro del alcance de R3: `AC-002-01`–`08`, `AC-002-10`, `AC-002-12` y `AC-002-13`.
- Demostrada la parte deportiva de `AC-002-09` y `AC-002-11`.
- Pendiente para R4: efecto económico del cambio de categoría y preservación efectiva de cuotas y pagos al inactivar una inscripción.
- Demostrados estructuralmente: `AC-033-01` y `AC-033-08`–`14` para datos deportivos.
- Permanecen en R4–R7 los beneficios, saldos, pagos históricos, conciliación y protección de operaciones financieras de `ACCEPTANCE-033`.

`ACCEPTANCE-002` y `ACCEPTANCE-033` no se declaran completamente aprobadas. La distribución de evidencia está formalizada en `docs/roadmap/R3_GATE_CORRECTION.md`.

## Gate propio de R3

El gate queda satisfecho cuando CI confirma conjuntamente:

- Compilación .NET sin errores ni advertencias.
- Pruebas de arquitectura e integración con PostgreSQL real aprobadas.
- Cliente OpenAPI regenerable y frontend compilable.
- Padrón e importación estructural aislados, auditados y protegidos por autorización backend.
- Ausencia de capacidades financieras adelantadas, datos reales, Producción y dinero real.

## Instrucción para iniciar R4

R4 debe partir de `main` después de fusionar este cierre. Antes del primer corte debe leer:

1. `AGENTS.md` y `README.md`.
2. Este cierre y `docs/roadmap/R3_GATE_CORRECTION.md`.
3. `docs/roadmap/ROADMAP-v1.md`.
4. `SPEC-003`, `ACCEPTANCE-003`, `SPEC-005`–`007` y sus ACCEPTANCE.
5. Los efectos económicos pendientes de `AC-002-09`, `AC-002-11` y `ACCEPTANCE-001`.
6. Las CON y ADR aplicables, manteniendo `DEC-170`.

El primer corte de R4 debe presentar alcance, parámetros y trazabilidad para aprobación explícita antes de implementar funcionalidad.

## Restricciones de traspaso

- R4 produce obligaciones determinísticas; no habilita cobros online ni dinero real.
- No se deben modificar retroactivamente cuotas ya generadas por un cambio de categoría.
- Las bajas lógicas deben conservar obligaciones e historial.
- Toda entidad financiera debe respetar club, disciplina, autorización backend, EF/RLS, auditoría, moneda y precisión aprobadas.
- Producción, datos reales, credenciales financieras y dinero real continúan prohibidos.
