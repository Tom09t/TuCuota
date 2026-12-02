# R3.4 — Carga y previsualización de importación deportiva

**Estado:** implementado localmente, pendiente de revisión y CI  
**Fecha:** 2026-12-01  
**Rama:** `codex/r3-import-preview`

## Parámetros aprobados

- Formato exclusivo `.xlsx`, sin macros ni fórmulas.
- Primera hoja no vacía.
- Columnas obligatorias: `DNI`, `Nombre`, `Apellido`, `Categoria`.
- Columnas opcionales: `FechaNacimiento`, `Telefono`, `Email`, `Tutor`.
- Máximo 5 MiB, 5.000 filas, 200 entradas ZIP y 20 MiB expandidos.
- DNI normalizado con la misma regla del alta individual.
- Categoría activa del ámbito, por nombre exacto ignorando mayúsculas y espacios.
- Idempotencia por SHA-256 del archivo dentro del club y disciplina.

## Alcance implementado

- Parser `.xlsx` defensivo basado en ZIP y XML, sin evaluación de fórmulas.
- Lote persistido con hash, nombre original, ámbito, responsable, fecha y contadores.
- Resultado persistido por fila con datos normalizados y clasificación `valid`, `duplicate` o `error`.
- Duplicado por DNI repetido en el archivo o inscripción existente en el ámbito.
- Error por campos obligatorios inválidos, fecha inválida, límites opcionales o categoría inexistente/inactiva/ambigua.
- Consulta consolidada para el delegado y limitada por disciplina para administradores.
- Auditoría transaccional, filtros EF, RLS forzada y FKs compuestas.
- API multipart, OpenAPI, generador TypeScript con soporte `FormData` e interfaz administrativa mínima.

## Invariantes

- Previsualizar no crea ni modifica jugadores, fichas, categorías o inscripciones.
- Repetir el mismo archivo en el mismo ámbito devuelve el lote existente.
- Un lote o fila no puede asociarse a otro club o disciplina.
- Un registro con error no se incorpora; este corte no incorpora ningún registro.
- No se procesan cuotas, beneficios, pagos ni datos financieros.

## Evidencia automatizada

- Archivo `.xlsx` real clasificado en filas válidas, duplicadas y con error.
- Inscripción existente detectada como duplicado.
- DNI repetido dentro del archivo detectado como duplicado.
- Categoría de otra disciplina detectada como error.
- Reintento idempotente por hash aunque cambie el nombre del archivo.
- Delegado con lectura y carga rechazada.
- Administrador de otra disciplina sin visibilidad del lote.

## Trazabilidad parcial

- `SPEC-002` y `AC-002-03`.
- Alcance estructural de `SPEC-033`.
- `AC-033-01`, `AC-033-08`, `AC-033-09`, `AC-033-13` y `AC-033-14`, todos con evidencia parcial.
- DEC-169 y RN-1852–RN-1871 aplicables.

## Fuera del corte

- Corrección o exclusión interactiva de filas.
- Aprobación y confirmación definitiva.
- Creación de jugadores, fichas o inscripciones desde el lote.
- Reversión de una importación.
- Beneficios, cuotas históricas, pagos, conciliación y cualquier operación financiera.

Este corte no completa `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` ni `ACCEPTANCE-033`.
