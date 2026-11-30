# R1 — Baseline de seguridad y cadena de suministro

**Estado:** en construcción

**Alcance:** controles bloqueantes de CI sobre secretos, dependencias e imágenes; sin despliegue ni credenciales productivas

## Controles del corte

El job `security` de `R1 Foundation CI` se ejecuta en cada pull request y push a `main` con permisos de sólo lectura. No recibe secretos del repositorio ni publica imágenes.

Aplica estos controles:

- Gitleaks revisa el historial Git completo y falla ante un secreto detectado; los valores encontrados se redactan del log.
- Trivy revisa los lockfiles del repositorio y falla ante vulnerabilidades corregibles de severidad `HIGH` o `CRITICAL`.
- Las imágenes de API, worker y web se construyen localmente dentro del runner y se escanean con el mismo umbral.
- El repositorio y cada imagen producen un SBOM CycloneDX JSON conservado como artefacto de CI durante 14 días.
- El repositorio y las tres imágenes producen informes de licencia; una licencia clasificada como prohibida bloquea el pipeline.

Las herramientas se ejecutan desde imágenes oficiales fijadas simultáneamente por versión y digest multi-arquitectura:

- Gitleaks `v8.30.1`: `sha256:c00b6bd0aeb3071cbcb79009cb16a60dd9e0a7c60e2be9ab65d25e6bc8abbb7f`.
- Trivy `0.76.2`: `sha256:8f6bb947dbc528902e11f2f5be52f7b519f6a39d5d148f41166f2040499768fb`.

La acción de publicación del artefacto también está fijada por SHA. Los SBOM no contienen credenciales y no constituyen una imagen publicable ni una autorización de despliegue.

## Política bloqueante

No se aceptan excepciones silenciosas. Un hallazgo debe resolverse mediante actualización, eliminación o mitigación trazable. Si existe un falso positivo demostrado, cualquier regla de exclusión requerirá un cambio versionado con alcance mínimo, justificación, propietario y revisión explícita.

`--ignore-unfixed` evita bloquear R1 por una vulnerabilidad para la que el proveedor todavía no ofrece corrección. El hallazgo continúa visible en evaluaciones posteriores y deberá bloquear un candidato productivo si su riesgo no fue formalmente tratado. Este criterio no reduce los gates de R7/R8 ni declara cumplida `ACCEPTANCE-034`.

Ante un secreto real, fallar el pipeline o borrar el archivo no alcanza: se revoca y rota la credencial, se identifican consumidores y exposición histórica, y se documenta el incidente conforme ADR-0017.

## Actualización y evidencia

Las versiones y digests se revisan mediante un PR separado. La actualización debe consultar el release oficial, verificar el manifest publicado y superar nuevamente los cuatro jobs de R1.

La evidencia mínima de este corte es:

- resultado exitoso del job `security`;
- cuatro SBOM CycloneDX descargables y cuatro informes de licencia;
- ausencia de secretos detectados en el historial alcanzable;
- ausencia de vulnerabilidades corregibles `HIGH/CRITICAL` en dependencias e imágenes.

## Límites

Este corte no firma imágenes o SBOM, no genera attestations de procedencia, no publica en un registry, no configura KMS, OIDC, rotación, cifrado productivo, WAF, penetration testing ni runtime administrado. Esos controles permanecen sujetos a sus gates posteriores.

No se habilitan datos reales, credenciales productivas, proveedores financieros ni dinero real.

## Trazabilidad

- ADR-0016 para artefactos reproducibles y promoción controlada.
- ADR-0017 para secretos fuera de Git e imágenes, escaneo, SBOM y cadena de suministro.
- Gate R1: pipeline que bloquea fallas obligatorias y ausencia de secretos versionados.
- Base parcial de `SPEC-030` y `AC-030-06`/`AC-030-08`.
- Base parcial de `SPEC-034` y `AC-034-02`/`AC-034-13`, sin declararlas cumplidas.
- DEC y RN vigentes bajo la precedencia de CON-011; DEC-170 continúa bloqueando dinero real.
