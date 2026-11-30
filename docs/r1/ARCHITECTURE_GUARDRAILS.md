# R1 — Guardrails de arquitectura

**Estado:** en construcción

**Alcance:** validación automática de los límites internos del monolito modular; sin funcionalidad de negocio

## Resultado del corte

El proyecto `TuCuota.ArchitectureTests` deja de ser un placeholder y aplica cinco reglas ejecutables:

- la solución conserva exactamente los nueve módulos aprobados;
- sólo los composition roots pueden referenciar módulos y ningún módulo referencia `TuCuota.Api` o `TuCuota.Worker`;
- los módulos sólo pueden depender de `TuCuota.BuildingBlocks` mientras no exista una excepción arquitectónica aprobada;
- el grafo de referencias entre proyectos de `src` no contiene ciclos;
- cada archivo declara namespaces propiedad de su assembly y ningún módulo consume directamente el namespace de otro.

Las reglas inspeccionan proyectos y fuentes durante `dotnet test`, por lo que una infracción bloquea el job `backend` de `R1 Foundation CI`. No se agregó una biblioteca externa de análisis y el restore continúa gobernado por los lockfiles existentes.

Las migraciones generadas por EF Core se excluyen únicamente de la regla de namespace porque su forma está controlada por tooling. Sus referencias de proyecto y assembly continúan cubiertas por el resto de los guardrails.

## Límites

Este corte no define reglas funcionales, identidad, autorización, infraestructura productiva ni comunicación de negocio entre módulos. Una futura dependencia entre módulos necesitará contrato explícito, dirección justificada y actualización aprobada de las reglas; no se habilita por conveniencia técnica.

No se declaran cumplidas `ACCEPTANCE-001`, `ACCEPTANCE-030`, `ACCEPTANCE-032` ni `ACCEPTANCE-034`. No se habilitan datos reales, credenciales productivas o dinero real.

## Trazabilidad

- ADR-0004: límites funcionales explícitos y validación automática de dependencias.
- ADR-0005: un assembly por módulo, composition roots y prohibición de ciclos.
- ADR-0006: propiedad exclusiva, comunicación explícita y prohibición de acceso directo entre módulos.
- Gate R1: pruebas de arquitectura base y pipeline que bloquea fallas obligatorias.
- `AC-030-07` y `AC-030-08`: base parcial para reglas críticas probadas y bloqueo ante verificación fallida.
- DEC y RN vigentes bajo la precedencia de CON-011.
