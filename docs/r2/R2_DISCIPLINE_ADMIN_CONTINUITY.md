# R2 — Continuidad de administradores de disciplina

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** séptimo corte vertical de R2

## Alcance

Este corte permite crear administradores adicionales, realizar bajas lógicas ordinarias y protege al último administrador activo de cada disciplina. Agrega la excepción auditada y la restauración exclusivas de superadministración, con revocación inmediata de sesiones.

## Decisiones de ejecución

- Delegados pueden crear y desactivar administradores de cualquier disciplina de su club.
- Administradores pueden crear y desactivar cuentas únicamente dentro de su propia disciplina.
- La verificación del último activo bloquea escrituras concurrentes sobre cuentas administrativas.
- El flujo ordinario nunca puede dejar una disciplina sin administrador activo.
- Superadministración puede ejecutar la excepción con un motivo de al menos diez caracteres.
- Solo superadministración puede restaurar una cuenta cuando no quedan administradores activos.
- Cada baja rota el `SecurityStamp` y revoca sesiones persistidas en la misma transacción.
- Altas, bajas, excepciones y restauraciones conservan ámbito, actor, sesión, motivo y resultado en auditoría.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 19 de integración correctas.
- La prueba crea un segundo administrador, desactiva uno, rechaza la baja del último, ejecuta la excepción global, comprueba la revocación y restaura el acceso.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-09`: cubierta para flujo ordinario, protección del último activo, excepción, auditoría y restauración.
- `AC-001-12`: ampliada con autorización diferenciada para delegado, administrador y superadministración.
- `CON-005–CON-007`: aplicadas con ámbito disciplinario, continuidad e historia preservada.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Identidad visual, recuperación de contraseña, categorías, inscripciones, cuotas, pagos, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- CON-005–CON-007.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- DEC-170 continúa bloqueando dinero real.
