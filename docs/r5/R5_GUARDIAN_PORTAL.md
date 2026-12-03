# R5.2 + R5.3 — Vínculos responsable–jugador y portal del responsable

**Estado:** implementado; pendiente de revisión y aprobación
**Decisiones aplicadas:** D1, D2 y D3, aprobadas por Tomi el 2026-12-03
**Trazabilidad:** SPEC/ACCEPTANCE-016; AC-004-01, 02 y 03

## Alcance

- **R5.2:** el administrador de disciplina vincula responsables de pago con inscripciones de su disciplina y revoca vínculos con motivo. El delegado general sólo consulta los vínculos de todo el club.
- **R5.3:** portal del responsable en `/portal/<slug-del-club>`. Se ingresa con el DNI del jugador y un código de un solo uso enviado al correo vinculado. Muestra la deuda de los jugadores vinculados y un detalle previo de las cuotas elegidas, sin pagar. El pago online llega con Mercado Pago en R6.

Fuera de alcance de este corte: rutas del superadministrador para vínculos, edición de un vínculo existente (hoy se revoca y se crea otro), envío real de correos (R5.5) y pago online (R6).

## Datos y propiedad (ADR-0006)

| Tabla | Módulo | Contenido |
|---|---|---|
| `access.guardians` | Access | Identidad del responsable por club: nombre, correo, `EmailVerifiedAt`. Correo único por club. |
| `access.guardian_otp_challenges` | Access | Desafíos OTP. Sólo se guarda el HMAC-SHA256 del código y del DNI, nunca el valor en claro. |
| `access.guardian_sessions` | Access | Sesiones del portal, revocables. |
| `sports.guardian_links` | Sports | Vínculo responsable ↔ inscripción. Un único vínculo activo por responsable, inscripción y disciplina; un trigger sólo permite pasar de vigente a revocado y bloquea `DELETE`. |

Todas las tablas tienen RLS forzada por club (y por disciplina en `sports.guardian_links`). El alta de un vínculo escribe la identidad (Access) y el vínculo (Sports) en la misma conexión y transacción (ADR-0010), con auditoría en ambos módulos.

## Reglas aprobadas (D1–D3)

- Código de 6 dígitos, válido 10 minutos y de un solo uso. Pedir otro invalida el anterior.
- 5 intentos fallidos bloquean el código.
- Reenvío no antes de 60 segundos (se devuelve el mismo desafío) y como máximo 5 códigos por hora por DNI. Al superar el límite, la respuesta es igual a la normal, no se envía nada y se audita `guardian.otp.throttled`.
- Además hay un límite por IP de 30 pedidos por minuto a `/api/portal/access/*`.
- La sesión vence tras 30 minutos sin actividad o 8 horas desde el ingreso; cerrar sesión la revoca.
- El correo queda verificado con el primer código usado (D2). El administrador ve si cada correo está verificado.
- Si hay varios responsables vinculados, el portal muestra los correos enmascarados y el responsable elige (D3).
- **Buzón de prueba:** no hay proveedor de correo todavía. En Development, o con `TuCuota:Portal:UseTestMailbox=true`, los códigos quedan en un buzón en memoria que el delegado (de su club) y el superadministrador ven en la pantalla de administración. Sin esa opción, el código no se entrega y queda un warning en el log. El envío real se integra antes de Producción.
- La clave HMAC sale de `TuCuota:Portal:SecretKey` (base64, 32 bytes o más). Sin ella, cada proceso usa una clave efímera y lo avisa en el log.

## Sin enumeración (AC-016-01)

- `POST /api/portal/access/start` responde siempre con al menos un destino enmascarado. Si el DNI no existe, no tiene vínculos o el club no existe, el destino es ficticio y estable para ese DNI.
- `POST /api/portal/access/code` responde siempre `202` con un id de desafío, exista o no el destino.
- `POST /api/portal/access/verify` responde `400 invalid_or_expired_code` para código incorrecto, vencido, usado, bloqueado o inexistente.

## Doble condición de acceso (AC-016-14, AC-016-16)

La sesión sólo identifica al responsable. Cada consulta (`GET /api/portal/fees`) y cada detalle previo (`POST /api/portal/payment-preview`) recalculan los vínculos vigentes en ese momento, así que una revocación corta el acceso en la sesión activa sin cerrarla. Una cuota de un jugador sin vínculo, revocado o ya pagada responde `422 fee_not_available`, igual que una inexistente.

## Endpoints

| Método y ruta | Quién | Uso |
|---|---|---|
| `GET /api/sports/guardian-links?enrollmentId=` | Administrador de disciplina, delegado | Lista vínculos (vigentes y revocados) |
| `POST /api/sports/guardian-links` | Administrador de disciplina | Crea responsable (si no existe) y vínculo |
| `POST /api/sports/guardian-links/{id}/revoke` | Administrador de disciplina | Revoca con motivo |
| `POST /api/portal/access/start` · `/code` · `/verify` | Anónimo | Ingreso por DNI + OTP |
| `GET /api/portal/antiforgery` · `/me` · `/fees` | Responsable | Token, sesión, deuda unificada |
| `POST /api/portal/payment-preview` | Responsable | Detalle previo, sin pagar |
| `DELETE /api/portal/session` | Responsable | Cerrar sesión |
| `GET /api/dev/guardian-mailbox` | Delegado, superadministrador | Buzón de prueba (sólo si está habilitado) |

La cookie del portal (`__Host-TuCuota.Portal`) es independiente de la administrativa.

## Evidencia

- `GuardianPortalTests.GuardianSeesOnlyLinkedFeesAfterOtpAndLosesAccessOnRevocation`: AC-016-01, 02, 03, 05–16 y AC-004-01–03.
- `GuardianPortalTests.OtpAttemptsResendsAndSessionsRespectApprovedLimits`: AC-016-03 y 04 con reloj controlado (intentos, reenvío, límite por hora, inactividad, auditoría y códigos sólo como hash).
- `PostgreSqlIsolationTests.GuardianIdentityOtpAndSessionTablesAreIsolatedByPostgreSqlRls`: RLS con el rol de la aplicación.
