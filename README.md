# Sistema Tu Cuota

SaaS multiclub de cuotas deportivas, con piloto inicial previsto para Obras Futsal.

## Estado

- `baseline-v1` aprobada.
- R0 cerrado y H1 autorizado.
- R1 cerrado oficialmente en `main` mediante el PR #12.
- El alcance propio de R2 está verificado; su cierre y la descomposición de evidencia acumulativa se documentan en `docs/r2/R2_CLOSURE.md`.
- El alcance propio de R3 está verificado; su cierre y la distribución de evidencia económica acumulativa se documentan en `docs/r3/R3_CLOSURE.md` y `docs/roadmap/R3_GATE_CORRECTION.md`.
- R4 es el siguiente incremento habilitado. Debe iniciarse desde `main` después de fusionar el cierre de R3 y requiere aprobación explícita de su primer corte.
- Producción, infraestructura productiva, datos reales, credenciales financieras y dinero real permanecen prohibidos.

El repositorio contiene la solución .NET 10, API y Worker, módulos, frontend React/TypeScript, PostgreSQL, migraciones, pruebas y documentación normativa.

## Verificación local

```powershell
dotnet build TuCuota.slnx --configuration Release
dotnet test TuCuota.slnx --configuration Release --no-build --no-restore
cd frontend
npm run generate:client
npm run build
```

Las pruebas de integración requieren Docker y utilizan PostgreSQL real mediante Testcontainers.

## Desarrollo local de acceso administrativo

El bootstrap de superadministración sólo se ejecuta en ambiente Development, con migraciones habilitadas y estas claves aportadas fuera del repositorio:

- `TuCuota__DevelopmentAdministrator__Email`
- `TuCuota__DevelopmentAdministrator__Password`

No existen credenciales predeterminadas. No usar datos ni secretos reales.

## Navegación

- `docs/baselines/`: baseline aprobada.
- `docs/specifications/` y `docs/acceptance/`: comportamiento normativo derivado.
- `docs/architecture/`: ADR y cierre técnico.
- `docs/roadmap/`: autorización H1 y orden de incrementos.
- `docs/r0/`, `docs/r1/`, `docs/r2/` y `docs/r3/`: decisiones y evidencia por incremento.
- `src/`, `tests/` y `frontend/`: implementación y verificaciones.

## Precedencia

Aplicar CON-011: CON aprobada, corrección explícita aprobada, excepción específica y regla original vigente. Los documentos derivados no pueden inventar requisitos ni declarar completa una SPEC con evidencia parcial. DEC-170 continúa bloqueando dinero real.
