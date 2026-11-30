# Candidato de cierre de R1 — Fundación ejecutable y controles transversales

**Estado:** candidato; pendiente de evidencia del PR de cierre  
**Fecha:** 2026-11-30  
**Baseline funcional:** `baseline-v1`

## Propósito

Consolidar entregables, gates y evidencia de R1 sin declarar cumplidas ACCEPTANCE funcionales de incrementos posteriores ni habilitar Producción, datos reales o dinero real.

## Verificación de entregables

| Entregable de `ROADMAP-v1` | Resultado | Evidencia principal |
|---|---|---|
| Hosts API y Worker, módulos y pruebas | Cumplido | solución, CI backend y `ARCHITECTURE_GUARDRAILS.md` |
| SPA, cliente OpenAPI y shell | Cumplido | CI frontend, `OPENAPI_VERTICAL.md` y `VISUAL_FOUNDATION_DECISION.md` |
| PostgreSQL, migraciones y convenciones EF | Cumplido | `PERSISTENCE_FOUNDATION.md` y pruebas Testcontainers |
| Tenant, RLS, auditoría, outbox/inbox e idempotencia | Cumplido | pruebas de aislamiento y documentos de fundación respectivos |
| Observabilidad, correlación y health checks | Cumplido | `OBSERVABILITY_FOUNDATION.md` y pruebas de integración |
| Contenedores y pipeline bloqueante | Cumplido | `CONTAINER_FOUNDATION.md` y workflow `R1 Foundation CI` |
| Secretos, vulnerabilidades, licencias y SBOM | En verificación | `SECURITY_BASELINE.md`, `LICENSE_REVIEW.md` y artefactos del PR de cierre |

## Gate de salida R1

| Condición | Estado | Evidencia |
|---|---|---|
| Recorrido API–base–frontend observable | Cumplido | endpoints técnicos, cliente generado, TanStack Query y prueba PostgreSQL real |
| Pruebas de arquitectura | Cumplido | suite de arquitectura bloqueante |
| Pruebas de aislamiento base | Cumplido | PostgreSQL real, filtro EF y RLS con casos negativos |
| Pipeline bloquea fallas obligatorias | Cumplido | PR #4–PR #11 y `R1 Foundation CI` |
| No existen secretos versionados | Cumplido | Gitleaks sobre historial completo |
| Revisión transitiva de licencias | En verificación | PAR-024 y evidencia pendiente del PR de cierre |

## Cobertura normativa

R1 aporta fundación transversal parcial para SPEC/ACCEPTANCE-001, 030, 032 y 034. No declara aceptada ninguna de ellas: identidad y autorización funcional corresponden a R2; despliegue, monitoreo productivo y readiness integral corresponden a R7/R8.

## Resultado provisional

R1 todavía no queda cerrado. El cierre requiere que el PR produzca todos los informes de licencia y SBOM sin bloqueos, que PAR-024 pase a `Aprobado` y que la evidencia final quede registrada después de los checks.

DEC-170 continúa bloqueando dinero real. No se habilitan Producción, infraestructura productiva, credenciales financieras ni datos reales.
