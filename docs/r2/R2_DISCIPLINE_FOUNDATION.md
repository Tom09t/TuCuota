# R2 — Fundación de disciplinas

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** quinto corte vertical de R2

## Alcance

Este corte incorpora disciplinas tenant-owned, creación por delegado o superadministración, consulta aislada por club y ciclo activo/inactivo exclusivo de superadministración. Incluye migración, filtros EF Core, RLS, auditoría, contrato OpenAPI e interfaz mínima.

## Decisiones de ejecución

- Cada disciplina tiene `ClubId` obligatorio y slug único dentro del club, no globalmente.
- Delegados crean disciplinas únicamente dentro del club obtenido de su sesión.
- Superadministración puede crear, inactivar y reactivar disciplinas mediante un camino global explícito que fija el tenant transaccional.
- La baja es lógica y conserva identificador, datos, fechas y auditoría.
- Las tablas usan filtro global EF Core y RLS `FORCE` con denegación por defecto.
- Cada cambio de estado exige motivo y registra actor, sesión, club, disciplina y resultado.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 17 de integración correctas.
- La prueba crea el mismo slug de disciplina en dos clubes, verifica que cada sesión solo observe el propio y comprueba que el ciclo de una disciplina no altera al otro tenant.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-05`: cubierta para creación y aislamiento de la disciplina. Categorías, inscripciones y cuotas se completarán en sus módulos.
- `AC-001-06`: cubierta para estado lógico y aislamiento. Deudas, inscripciones y generación de cuotas se completarán en sus módulos.
- `AC-001-12`: ampliada con aislamiento tenant de disciplinas en API, EF Core y PostgreSQL.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Administradores de disciplina, protección del último administrador, categorías, inscripciones, cuotas, pagos, identidad visual, recuperación de contraseña, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- CON-005–CON-007.
- DEC-170 continúa bloqueando dinero real.
