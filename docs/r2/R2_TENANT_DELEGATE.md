# R2 — Primer delegado y acceso tenant-aware

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-11-30
**Incremento:** segundo corte vertical de R2

## Alcance

Este corte incorpora cuentas administrativas pertenecientes a un club, creación del primer delegado por superadministración, autenticación por slug, correo y contraseña, sesiones tenant revocables, bloqueo temporal, rate limiting, auditoría y una vista mínima limitada al club autenticado.

## Decisiones de ejecución

- La cuenta se identifica por `(ClubId, NormalizedEmail)`; un correo puede repetirse en clubes diferentes.
- El primer delegado solo puede ser creado por una sesión global de superadministración.
- Las contraseñas usan `PasswordHasher` de ASP.NET Core Identity y nunca se registran.
- Cinco contraseñas fallidas bloquean la cuenta durante quince minutos; el endpoint de login también limita solicitudes por dirección de red.
- La cookie contiene el ámbito firmado para iniciar la revalidación, pero la sesión, cuenta, rol, estado y `SecurityStamp` se verifican contra PostgreSQL en cada solicitud.
- El `TenantContext` se fija una sola vez por unidad de trabajo desde la sesión validada.
- Las consultas tenant usan filtro global de EF Core, transacción con `app.club_id` y RLS `FORCE` con denegación por defecto.
- La creación, autenticación, intentos fallidos y bloqueo generan auditoría sin secretos.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 14 de integración correctas.
- Las pruebas integrales crean dos clubes con el mismo correo, autentican ambas cuentas y comprueban que cada sesión solo observa su club.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-02`: aislamiento efectivo entre cuentas de clubes.
- `AC-001-07`: correo repetible con cuentas, credenciales, estado y sesiones independientes.
- `AC-001-12`: rechazo backend de un delegado ante rutas globales y aislamiento por EF/RLS.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Recuperación de contraseña, múltiples delegados, excepción y restauración del último delegado, administradores de disciplina, disciplinas, identidad visual, ciclo de vida del club, MFA productivo, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- CON-012.
- DEC-170 continúa bloqueando dinero real.
