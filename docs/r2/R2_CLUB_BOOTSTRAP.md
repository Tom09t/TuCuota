# R2 — Alta y consulta de clubes por superadministración

**Estado:** implementado, pendiente de CI y aceptación del PR  
**Fecha:** 2026-11-30  
**Incremento:** primer corte vertical de R2

## Alcance

Este corte incorpora una identidad global de superadministración, autenticación por cookie, sesiones persistidas y revocables, protección antiforgery, alta y listado de clubes, migración PostgreSQL, auditoría transaccional, contrato OpenAPI y una interfaz mínima accesible.

El bootstrap del superadministrador funciona exclusivamente en Desarrollo cuando correo y contraseña se suministran juntos mediante configuración externa. No existen credenciales predeterminadas ni secretos versionados.

## Decisiones de ejecución

- El superadministrador es global y no pertenece a un club ficticio.
- La cookie es `Secure`, `HttpOnly`, host-only y `SameSite=Lax`.
- Cada solicitud privada revalida sesión, vigencia, estado de la identidad y `SecurityStamp` contra PostgreSQL.
- Las operaciones modificadoras validan antiforgery en el backend.
- El identificador del club se genera en el servidor y el slug posee unicidad global en PostgreSQL.
- El alta y su auditoría se guardan mediante el mismo `SaveChanges` transaccional.
- La auditoría usa como ámbito el club recién creado, conservando el modelo tenant-scoped y RLS de R1.
- No se agregó una biblioteca visual externa ni una dependencia runtime nueva. PAR-017 se reevalúa para este corte mediante HTML semántico, CSS propio, foco visible y diseño responsive.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 11 de integración correctas.
- Las pruebas de integración usan PostgreSQL 18.7 real mediante Testcontainers.
- `npm run generate:client`: cliente sincronizado con OpenAPI 3.1.
- `npm run build`: TypeScript y Vite correctos.

## Cobertura

- `AC-001-01`: cubierta para alta por superadministración y denegación anónima.
- `AC-001-02`: cubierta parcialmente para unicidad global del slug; el aislamiento entre cuentas de clubes queda pendiente.
- `AC-001-12`: base parcial mediante política global, sesión servidor y rechazo de solicitudes sin autorización o antiforgery.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Disciplinas, identidad visual institucional, cuentas tenant-aware, delegados, administradores de disciplina, recuperación, MFA productivo, inactivación/reactivación, jugadores, cuotas, pagos, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- CON-011.
- DEC-170 continúa bloqueando dinero real.
