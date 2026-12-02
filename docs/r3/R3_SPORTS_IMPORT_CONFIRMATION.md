# R3.5 — Revisión y confirmación de importación deportiva

**Estado:** implementado localmente, pendiente de revisión y CI  
**Fecha:** 2026-12-02  
**Rama:** `codex/r3-import-confirmation`

## Parámetros aprobados

- Las filas con error se resuelven excluyéndolas o cargando un Excel corregido como lote nuevo; no se editan datos personales dentro del lote.
- Una fila duplicada no se importa.
- La confirmación queda bloqueada mientras exista una fila con error no excluida.
- Sólo se incorporan filas válidas y no excluidas.
- Un DNI global existente reutiliza la identidad; una ficha existente del club se preserva sin sobrescribirla.
- Sólo se crea la inscripción faltante en la disciplina y la categoría se revalida al confirmar.
- Reconfirmar el mismo lote devuelve idempotentemente el resultado ya registrado.
- Exclusión, restauración y confirmación corresponden al administrador de disciplina; el delegado conserva acceso de sólo lectura.

## Alcance implementado

- Exclusión y restauración auditadas de filas antes de confirmar.
- Confirmación transaccional con bloqueo pesimista del lote para serializar intentos concurrentes.
- Revalidación de categoría activa, perfil vigente e inexistencia de una inscripción creada después de la previsualización.
- Creación de identidad global, ficha del club e inscripción únicamente cuando faltan, sin modificar fichas existentes.
- Estado, cantidad importada, responsable y fecha de confirmación persistidos en el lote.
- API, OpenAPI, cliente TypeScript e interfaz administrativa para revisar, excluir/restaurar y confirmar.

## Invariantes

- Un lote confirmado es inmutable y su reconfirmación no duplica jugadores, fichas ni inscripciones.
- La autorización se aplica en backend y el ámbito continúa protegido mediante filtros EF y RLS forzada.
- La confirmación completa, los registros creados y la auditoría comparten una misma transacción.
- No se incorporan filas duplicadas, con error ni válidas excluidas.
- No se procesan cuotas, beneficios, pagos ni datos financieros.

## Evidencia automatizada

- Bloqueo de confirmación ante un error pendiente.
- Exclusión del error y confirmación de una única fila válida.
- Rechazo de confirmación por delegado y ocultamiento para otra disciplina.
- Reconfirmación idempotente y rechazo de cambios sobre un lote confirmado.
- Verificación de que la inscripción importada se crea una sola vez.

## Trazabilidad parcial

- `SPEC-002`, `AC-002-03` y `AC-002-05`.
- Flujo de revisión y aprobación de `SPEC-033`.
- `AC-033-10`, `AC-033-11`, `AC-033-12`, `AC-033-13` y `AC-033-14`.
- DEC-169 y RN-1852–RN-1871 aplicables.

## Fuera del corte

- Edición en línea de datos personales dentro del lote.
- Reversión de una importación confirmada.
- Beneficios, cuotas históricas, pagos, conciliación y cualquier operación financiera.

Este corte no completa `SPEC-002`, `ACCEPTANCE-002`, `SPEC-033` ni `ACCEPTANCE-033`.
