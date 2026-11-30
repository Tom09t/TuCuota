# Cierre de R1 — Fundación ejecutable y controles transversales

**Estado:** cerrado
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
| Secretos, vulnerabilidades, licencias y SBOM | Cumplido | `SECURITY_BASELINE.md`, `LICENSE_REVIEW.md`, run `46519335315` y artefacto `15427600103` |

## Gate de salida R1

| Condición | Estado | Evidencia |
|---|---|---|
| Recorrido API–base–frontend observable | Cumplido | endpoints técnicos, cliente generado, TanStack Query y prueba PostgreSQL real |
| Pruebas de arquitectura | Cumplido | suite de arquitectura bloqueante |
| Pruebas de aislamiento base | Cumplido | PostgreSQL real, filtro EF y RLS con casos negativos |
| Pipeline bloquea fallas obligatorias | Cumplido | PR #4–PR #11 y `R1 Foundation CI` |
| No existen secretos versionados | Cumplido | Gitleaks sobre historial completo |
| Revisión transitiva de licencias | Cumplido | PAR-024, run `46519335315` y artefacto `15427600103` |

## Cobertura normativa

R1 aporta fundación transversal parcial para SPEC/ACCEPTANCE-001, 030, 032 y 034. No declara aceptada ninguna de ellas: identidad y autorización funcional corresponden a R2; despliegue, monitoreo productivo y readiness integral corresponden a R7/R8.

## Evidencia del cierre

- Commit inicial del candidato: `92611e63f1929cb8ee457715604769a1cdd67b14`.
- `R1 Foundation CI` run `46519335315`: satisfactorio en backend, frontend, containers y security.
- `R0 Documentation CI` run `46519335565`: satisfactorio.
- Artefacto `15427600103`: cuatro SBOM y cuatro informes de licencia, digest `sha256:bca178e4c37dc7437c95adb8b291c3149266143e0157eb28613d69db4e7a4a0f`.

## Resultado

R1 queda cerrado porque sus entregables y su gate de salida fueron verificados, PAR-017 fue resuelto para el shell técnico y PAR-024 fue aprobado para los artefactos de R1.

DEC-170 continúa bloqueando dinero real. No se habilitan Producción, infraestructura productiva, credenciales financieras ni datos reales.
