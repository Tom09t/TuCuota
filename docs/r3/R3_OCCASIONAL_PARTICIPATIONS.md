# R3.3 — Participaciones ocasionales

**Estado:** implementado localmente, pendiente de revisión y CI  
**Fecha:** 2026-12-01  
**Rama:** `codex/r3-occasional-participations`

## Alcance implementado

- Registro histórico de una participación ocasional para una inscripción activa.
- Categoría ocasional activa y perteneciente al mismo club y disciplina.
- Conservación de la categoría habitual y de la inscripción original sin modificaciones.
- Consulta por administrador de disciplina, delegado general y superadministrador dentro de su ámbito.
- Alta por administrador de disciplina y superadministrador; delegado de solo lectura.
- Auditoría transaccional de cada alta.
- Filtros EF, RLS forzada y claves foráneas compuestas por club y disciplina.
- Migración PostgreSQL, API, OpenAPI, cliente TypeScript e interfaz administrativa mínima.

## Evidencia automatizada

- Registrar una participación en otra categoría no cambia la categoría activa de la inscripción.
- La categoría habitual no puede registrarse como participación ocasional.
- Una categoría de otra disciplina es rechazada.
- Un delegado puede consultar, pero no crear participaciones.
- Las restricciones compuestas impiden asociar inscripción o categoría de otro ámbito.

## Trazabilidad parcial

- `SPEC-002`, apartado Categorías.
- `AC-002-10` — participación ocasional sin nueva inscripción.
- DEC-017, DEC-029 y RN aplicables de `RN-0098`–`RN-0101` y `RN-0166`–`RN-0171`.
- CON-005 y CON-013 para autorización y baja exclusivamente disciplinaria.

## Fuera del corte

- Generación o modificación de cuotas y cualquier otro efecto económico.
- Importación Excel, lotes, previsualización, errores, duplicados, aprobación e idempotencia.
- Participaciones entre disciplinas diferentes.
- Producción, datos reales, pagos o dinero real.

Este corte aporta evidencia deportiva para `AC-002-10`, pero no completa `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` ni `ACCEPTANCE-033`.
