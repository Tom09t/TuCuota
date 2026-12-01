# R3.2 — Ciclo de vida del padrón deportivo

**Estado:** implementado localmente, pendiente de revisión y CI  
**Fecha:** 2026-12-01  
**Rama:** `codex/r3-sports-registry-lifecycle`

## Alcance implementado

- Modificación de la ficha del jugador dentro de su club y desde una disciplina en la que está inscripto.
- Inscripciones independientes del mismo jugador en varias disciplinas del club.
- Modificación, inactivación y reactivación de categorías dentro de la disciplina autorizada.
- Inactivación y reactivación de una inscripción exclusivamente en su disciplina.
- Cambio de categoría con historial inmutable de categoría anterior, nueva y fecha.
- Rechazo de categorías inactivas o ajenas al ámbito para nuevas asignaciones.
- Delegado general con consulta y sin mutaciones.
- Auditoría transaccional de todas las mutaciones.
- Migración PostgreSQL, filtros EF y RLS para el historial de categorías.
- API, OpenAPI, cliente TypeScript e interfaz administrativa mínima.

## Evidencia automatizada

- Un jugador conserva una ficha de club y dos inscripciones disciplinarias independientes.
- Editar la ficha no crea otra identidad ni otra ficha dentro del club.
- Cambiar categoría conserva categoría anterior, nueva y fecha.
- Inactivar una inscripción no afecta la inscripción de otra disciplina.
- Una categoría inactiva no puede asignarse.
- Un delegado no puede reactivar una inscripción.
- Las pruebas existentes mantienen aislamiento entre clubes y disciplinas en API, EF y PostgreSQL RLS.

## Trazabilidad parcial

- `SPEC-002`: ficha por club, varias disciplinas, categorías, cambios e inactivación disciplinaria.
- `AC-002-05`, `AC-002-06`, parte estructural de `AC-002-09`, `AC-002-11`, `AC-002-12` y `AC-002-13`.
- DEC-013–DEC-018 y DEC-027–DEC-029.
- RN-0071–RN-0101 y RN-0154–RN-0171 aplicables.
- CON-005 y CON-013.

## Fuera del corte

- Efectos económicos del cambio de categoría y preservación efectiva de cuotas o pagos.
- Participaciones ocasionales.
- Importación Excel, lotes, previsualización, clasificación de errores y duplicados, aprobación e idempotencia.
- Cuotas, beneficios, pagos u operaciones financieras.

Este corte no completa `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` ni `ACCEPTANCE-033`. Los efectos económicos de `AC-002-09` y la preservación financiera de `AC-002-11` requieren R4; no se declaran demostrados anticipadamente.
