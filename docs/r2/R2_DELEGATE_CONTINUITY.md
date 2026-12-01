# R2 — Continuidad administrativa de delegados

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-11-30
**Incremento:** tercer corte vertical de R2

## Alcance

Este corte permite múltiples delegados por club, creación por un delegado autenticado, baja lógica ordinaria y protección del último delegado activo. Incorpora además la excepción y restauración exclusivas de superadministración, revocación inmediata de sesiones y auditoría obligatoria con motivo.

## Decisiones de ejecución

- Los delegados solo crean y administran cuentas dentro del club de su sesión.
- La baja ordinaria bloquea la tabla tenant durante la verificación para impedir que dos operaciones concurrentes eliminen a los últimos delegados activos.
- Un delegado no puede desactivar al último delegado activo del club.
- Superadministración puede ejecutar la excepción únicamente con un motivo explícito de al menos diez caracteres.
- Solo superadministración restaura una cuenta delegada inactiva.
- Toda baja rota el `SecurityStamp` y revoca las sesiones persistidas de la cuenta en la misma transacción.
- Las altas, bajas ordinarias, excepciones y restauraciones conservan actor, sesión, ámbito, resultado y motivo en auditoría.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 15 de integración correctas.
- La prueba de continuidad crea un segundo delegado, desactiva uno, rechaza la baja del último, ejecuta la excepción global, comprueba la revocación de sesión y restaura el acceso.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-10`: cubierta para flujo ordinario, excepción, revocación y restauración.
- `AC-001-12`: ampliada con autorización tenant y global diferenciada.
- `CON-012`: aplicada con baja lógica, auditoría e historia preservada.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Recuperación de contraseña, administradores de disciplina, disciplinas, identidad visual, ciclo de vida del club, MFA productivo, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- CON-012 y DEC-022.
- DEC-170 continúa bloqueando dinero real.
