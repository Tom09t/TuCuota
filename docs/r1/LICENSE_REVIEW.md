# R1 — Revisión transitiva de licencias y atribuciones

**Estado:** candidato; pendiente de evidencia del PR de cierre  
**Fecha de corte:** 2026-11-30

## Alcance

La revisión cubre manifests y lockfiles, dependencias directas y transitivas, imágenes, paquetes del sistema operativo y GitHub Actions usados por R1. No constituye asesoramiento jurídico ni aprueba dependencias futuras.

## Control reproducible

El job `security` ejecuta Trivy sobre el repositorio y sobre las imágenes de API, worker y web. Una licencia clasificada como `forbidden` por Trivy se representa con severidad `CRITICAL` y bloquea el pipeline. Los informes JSON completos, el SBOM del repositorio y los SBOM de las tres imágenes se conservan como artefactos.

Las licencias recíprocas, de aviso o desconocidas no se aprueban automáticamente: permanecen visibles en los informes para revisión de atribución y contexto de distribución. Una excepción requiere cambio versionado, justificación y revisión explícita.

## Inventario de fronteras

| Frontera | Fuente reproducible | Evidencia |
|---|---|---|
| NuGet directo y transitivo | `packages.lock.json` y SBOM del repositorio | `tucuota-repository.cdx.json` |
| npm directo y transitivo | `frontend/package-lock.json` | informe y SBOM del repositorio |
| Imágenes y paquetes de SO | Dockerfiles fijados por digest | tres informes de licencia y tres SBOM |
| GitHub Actions | workflows fijados por SHA | inventario de este documento |

## Actions y herramientas

- `actions/checkout` — MIT.
- `actions/setup-dotnet` — MIT.
- `actions/setup-node` — MIT.
- `actions/upload-artifact` — MIT.
- Gitleaks — MIT.
- Trivy — Apache-2.0.

## Avisos principales

Se conservan los avisos y textos de licencia suministrados por cada paquete e imagen. Las dependencias runtime directas usan MIT, Apache-2.0 o PostgreSQL según el inventario aprobado de R0. Los componentes GPL/LGPL que puedan existir como paquetes del sistema se distribuyen sin modificación bajo los avisos de sus imágenes base; su presencia debe seguir visible en el informe y no autoriza copiar código hacia componentes propietarios.

## Resultado sobre PAR-024

PAR-024 permanece `En verificación` hasta que el PR de cierre produzca informes sin licencias bloqueantes y los artefactos esperados. Solo después de esa evidencia podrá actualizarse a `Aprobado` y cerrarse R1.

## Trazabilidad

- ADR-0015 y ADR-0017.
- R0-D09 y R0-D23.
- PAR-005 y PAR-024.
- Gate de salida R1 de `ROADMAP-v1`.
