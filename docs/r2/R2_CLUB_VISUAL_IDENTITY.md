# R2 — Identidad visual institucional

**Estado:** implementado, pendiente de CI y aceptación del PR
**Fecha:** 2026-12-01
**Incremento:** octavo corte vertical de R2

## Alcance

Este corte incorpora nombre visible, logotipo, colores y portada por club, con valores predeterminados, edición por superadministración o delegado, rechazo al administrador de disciplina, auditoría antes/después y lectura pública por slug.

## Decisiones de ejecución

- Un club nuevo toma su nombre como nombre visible y usa colores institucionales predeterminados.
- Logotipo y portada son URLs HTTPS opcionales; no se incorporó todavía almacenamiento de archivos.
- Las URLs rechazan credenciales embebidas y longitudes superiores a 2048 caracteres.
- Los colores usan el formato hexadecimal `#RRGGBB`.
- Solo superadministración y el delegado del propio club pueden editar.
- La lectura pública únicamente expone identidad de clubes activos.
- Cada cambio registra valores anteriores y nuevos, actor, sesión, club y fecha.
- La misma identidad actualizada alimenta la vista administrativa y el contrato público.

## Evidencia local

- `dotnet build TuCuota.slnx --configuration Release --no-restore`: correcto, sin advertencias.
- `dotnet test TuCuota.slnx --configuration Release --no-build --no-restore`: 5 pruebas de arquitectura y 20 de integración correctas.
- La prueba valida valores predeterminados, edición por delegado, reflejo público, rechazo al administrador de disciplina, edición global y auditoría antes/después.
- `npm run generate:client` y `npm run build`: correctos.

## Cobertura

- `AC-001-11`: cubierta para permisos, reflejo público/administrativo y auditoría.
- `CON-008`: aplicada para superadministración, delegado y administrador de disciplina.
- `AC-001-12`: ampliada con rechazo backend del rol disciplinario.

No se declara completa `SPEC-001` ni aceptada `ACCEPTANCE-001`.

## Fuera de alcance

Carga y transformación de archivos, recuperación de contraseña, categorías, inscripciones, cuotas, pagos, Producción, datos reales y dinero real.

## Trazabilidad

- SPEC-001 y ACCEPTANCE-001.
- CON-008 y DEC-012.
- ADR-0007, ADR-0009, ADR-0013 y ADR-0017.
- DEC-170 continúa bloqueando dinero real.
