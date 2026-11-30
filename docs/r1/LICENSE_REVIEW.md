# R1 — Revisión transitiva de licencias y atribuciones

**Estado:** aprobada para R1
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

## Evidencia efectiva

- Commit evaluado: `92611e63f1929cb8ee457715604769a1cdd67b14`.
- Run `R1 Foundation CI`: `46519335315`, satisfactorio.
- Run `R0 Documentation CI`: `46519335565`, satisfactorio.
- Artefacto: `15427600103`, `r1-security-sboms`, 91.843 bytes.
- Digest del artefacto: `sha256:bca178e4c37dc7437c95adb8b291c3149266143e0157eb28613d69db4e7a4a0f`.
- Vencimiento operativo del artefacto de CI: 2026-12-14; la configuración reproducible permanece versionada.

## Resultado sobre PAR-024

PAR-024 queda `Aprobado para R1`: el pipeline no detectó licencias prohibidas y publicó los informes y SBOM requeridos. Debe revalidarse ante nuevas dependencias, nuevas imágenes o antes de distribuir un candidato productivo; la revisión jurídica posterior continúa siendo obligatoria cuando aplique.

## Trazabilidad

- ADR-0015 y ADR-0017.
- R0-D09 y R0-D23.
- PAR-005 y PAR-024.
- Gate de salida R1 de `ROADMAP-v1`.
