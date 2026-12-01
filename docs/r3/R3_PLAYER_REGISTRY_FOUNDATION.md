# R3.1 — Fundación del padrón deportivo

**Estado:** implementado localmente, pendiente de revisión y CI  
**Fecha:** 2026-12-01  
**Rama:** `codex/r3-player-registry-foundation`

## Alcance implementado

- Identidad global de jugador por DNI normalizado.
- Ficha independiente por club.
- Categorías pertenecientes a una disciplina.
- Alta individual atómica de jugador, ficha e inscripción.
- Inscripción única por jugador, club y disciplina.
- Una categoría activa asignada a la inscripción inicial.
- Consulta por administrador de disciplina, delegado y superadministrador.
- Mutaciones limitadas al administrador de disciplina o superadministrador.
- Persistencia propia del módulo `Sports`, migración PostgreSQL, filtros EF y RLS.
- Auditoría transaccional de altas dentro del esquema `sports`.
- API, OpenAPI, cliente TypeScript e interfaz administrativa mínima.

El DNI se normaliza eliminando espacios, puntos, guiones y barras. El valor resultante debe contener únicamente dígitos, conserva ceros iniciales y no impone una longitud nacional fija.

## Evidencia automatizada

- Alta con datos obligatorios y opcionales ausentes.
- Reutilización de una identidad global entre dos clubes sin compartir fichas.
- Inscripciones independientes por club y disciplina.
- Rechazo de inscripción duplicada.
- Delegado con lectura y mutaciones denegadas por backend.
- Restricciones compuestas para impedir asociaciones cruzadas.
- Aislamiento EF y PostgreSQL RLS entre clubes y disciplinas.
- Auditoría de categoría e inscripción.

## Trazabilidad parcial

- `SPEC-002`: identidad global, ficha por club, categorías, inscripción y autorización.
- `AC-002-01`, `AC-002-02`, `AC-002-07`, `AC-002-08` y `AC-002-13`.
- Evidencia estructural parcial de `AC-002-03`, `AC-002-04` y `AC-002-06`.
- DEC-013–DEC-017, DEC-027–DEC-028.
- RN-0071, RN-0073–RN-0097 y RN-0154–RN-0165 aplicables.
- CON-005 y CON-013.
- ADR-0004–ADR-0009, ADR-0011, ADR-0013–ADR-0015 y ADR-0017.

## Fuera del corte

- Importación Excel, lotes, previsualización, errores, duplicados e idempotencia de importación.
- Cambio o historial de categoría posterior al alta.
- Inactivación de categorías, fichas o inscripciones.
- Participación ocasional.
- Cuotas, beneficios, pagos y efectos económicos.

Este corte no completa `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` ni `ACCEPTANCE-033`. Los efectos de `AC-002-09`, `AC-002-10` y la preservación financiera de `AC-002-11` continúan dependiendo de R4 y requieren una corrección explícita del gate antes del cierre de R3.
