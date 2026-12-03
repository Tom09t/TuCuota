# R6.6 — Pagos inciertos y evidencia financiera

**Estado:** implementado; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md`; continúa `R6_ONLINE_CHECKOUT.md` y `R6_AVAILABILITY.md`
**Especificación:** `SPEC-019` / `ACCEPTANCE-019` (estado incierto y resolución excepcional) y `SPEC-020` / `ACCEPTANCE-020`
**Decisiones:** E8, E9 y E10 aprobadas por Tomi el 2026-12-03.

## Pago incierto

Un checkout queda `Uncertain` cuando la pasarela informa un resultado que no se puede imputar con seguridad: aprobado sin importe (devolución, contracargo u otro detalle), aprobado por un importe distinto, sin identificador de pago o sobre cuotas que ya no están pendientes (R6.1).

- Las cuotas siguen protegidas: no entran en otro checkout ni admiten pago externo (AC-019-10).
- Se registra desde cuándo está incierto. Superado el plazo del proveedor (**48 h**, E8, configurable por el superadministrador en la configuración del proveedor de R6.5) se avisa **una sola vez** a los administradores de la disciplina y a los superadministradores, sin cambiar el estado ni liberar cuotas (AC-019-11).
- El administrador de la disciplina consulta el caso y aporta evidencia, pero no puede liberarlo (AC-019-12).

## Resolución excepcional (sólo superadministrador)

`POST /api/admin/uncertain-payments/{club}/{disciplina}/{checkout}/resolve` con justificación (20 a 2000 caracteres), evidencia y la referencia de la operación.

1. **Evidencia (E9):** al menos un archivo vigente de esta operación, de tipo *respuesta del soporte del proveedor* o *reporte de actividad de la cuenta*. Una declaración del administrador no es un tipo aceptado.
2. **Identificación:** el superadministrador indica la referencia que figura en la evidencia; debe ser la referencia externa (`tc2-…`), la de la pasarela o el identificador de pago.
3. **Confirmación oficial primero:** se consulta a la pasarela en ese momento. Si informa un cobro aprobado con importe, se rechaza (`409 official_payment_confirmed`, AC-019-15). Si la pasarela no responde, se pide reintentar (`503`): nunca se resuelve sin esa consulta.
4. **Efecto:** el checkout pasa a `Released`, se liberan las cuotas para un nuevo intento y se guarda la resolución (proveedor, disciplina, cuotas, actor, sesión, fecha, motivo, evidencia y lo que respondió la pasarela). No se crea otro checkout y el intento original se conserva (AC-019-13/17). Se avisa a la disciplina.

Las resoluciones no se pueden modificar ni borrar (trigger). Sólo pueden **señalarse para revisión**, una vez:
- si se corrige una evidencia usada para resolver (AC-020-13/14);
- si después la pasarela informa un cobro aprobado: además se registra una **discrepancia** sin imputar nada (AC-019-16). Los estados de revisión de las discrepancias llegan con R6.7 (E11).

Un checkout `Released` se sigue consultando cuando llega un aviso de la pasarela o alguien lo abre. La consulta periódica de liberados queda para la conciliación de R6.7.

## Evidencia (SPEC-020, E10)

- **Formatos:** PDF, JPG y PNG de hasta 10 MB, validados por la firma del contenido (no por el nombre ni el tipo declarado).
- **Repositorio privado compatible con S3**, con clave `club/disciplina/checkout/evidencia`. Cada archivo se cifra con su propia clave AES-256-GCM, protegida con la clave de la aplicación (Data Protection); el repositorio sólo ve contenido cifrado. Se guarda el SHA-256 y se verifica en cada descarga.
- **Inmutable:** el objeto se escribe con `If-None-Match: *` y la fila no se puede cambiar (trigger). Corregir crea una **versión nueva con motivo obligatorio**; la anterior queda marcada como reemplazada y sigue disponible.
- **Accesos temporales de 5 minutos**, sólo para quien los pidió. Cada descarga exige sesión y revalida el ámbito (club y disciplina, o superadministrador). Pedidos fuera de ámbito, vencidos o de otra persona se rechazan y quedan auditados. Respuesta con `Cache-Control: no-store`.
- **Retención global** configurable por el superadministrador (10 a 30 años; 10 por defecto, mínimo del art. 328 CCyCN **a confirmar con asesoramiento legal**). Al vencer, el procesador elimina el archivo salvo que el pago siga incierto, su resolución esté señalada o haya una discrepancia abierta. La fila, la resolución y la auditoría permanecen (AC-020-02/03/04).

## Configuración

```
TuCuota:Payments:Evidence:ServiceUrl = https://<repositorio S3>
TuCuota:Payments:Evidence:Bucket     = <bucket privado>
TuCuota:Payments:Evidence:AccessKey  = <secreto fuera del repo>
TuCuota:Payments:Evidence:SecretKey  = <secreto fuera del repo>
```

Sin esta configuración no se aceptan evidencias ni resoluciones (`503 evidence_storage_unavailable`); las alertas siguen funcionando. En `compose.yml` se agregó un repositorio de desarrollo con credenciales sólo de desarrollo.

**Cambio respecto de E10:** la propuesta decía MinIO para desarrollo, pero MinIO ya no publica imágenes en Docker Hub. Se usa **VersityGW** (`versity/versitygw:v1.11.0`, Apache-2.0), igualmente compatible con S3. El código usa el SDK estándar de S3 y no depende del servidor.

## Superficie

| Quién | Ruta |
|---|---|
| Administrador de la disciplina | `GET /api/payments/uncertain`, `POST /api/payments/uncertain/{checkout}/evidence`, `POST /api/payments/uncertain/evidence/{id}/access` |
| Superadministrador | `GET /api/admin/uncertain-payments`, `POST …/{club}/{disciplina}/{checkout}/evidence`, `POST …/{club}/{disciplina}/evidence/{id}/access`, `POST …/{club}/{disciplina}/{checkout}/resolve`, `GET/PUT /api/payments/evidence-retention` |
| Ambos (con sesión) | `GET /api/payments/evidence/downloads/{token}` |

Frontend: sección "Pagos online inciertos" para el administrador de la disciplina y para el superadministrador (con la resolución), y "Conservación de evidencia". El portal muestra al responsable "Sin cobro" para un pago resuelto.

## Evidencia de pruebas

`OnlineCheckoutTests.UncertainPaymentsNeedExternalEvidenceAndOnlyTheSuperadministratorReleasesThem`, contra PostgreSQL y un repositorio S3 reales:
cuotas protegidas; aislamiento por disciplina; tipo, formato y tamaño; cifrado en el repositorio; objeto y fila inmutables; acceso temporal, vencido, de otra disciplina y sin sesión, auditados; versión corregida con motivo; el administrador no resuelve; justificación, evidencia vigente y referencia obligatorias; rechazo con cobro oficial; resolución válida y nuevo intento; corrección posterior que señala la resolución; cobro tardío que crea una discrepancia sin imputar; alerta única a las 48 h sin cambiar estado; retención con preservación y eliminación sólo del archivo.

## Pendiente

- **Persistir el anillo de claves de Data Protection** antes de cualquier entorno publicado (R6.8): sin eso, al reiniciar se pierden las claves y las evidencias y tokens quedan ilegibles. En el entorno de desarrollo efímero no aplica.
- Estados de revisión de discrepancias y consulta periódica de liberados (R6.7, E11).
- Confirmar con asesoramiento legal el plazo de 10 años (E10).
