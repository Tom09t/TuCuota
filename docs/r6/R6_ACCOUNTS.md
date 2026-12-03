# R6.3 — Cuenta receptora por disciplina

**Estado:** implementado contra el simulador; pendiente de revisión y aprobación
**Plan:** `R6_PLAN.md` (E4, E5 y E6 aprobadas por Tomi el 2026-12-03); continúa `R6_WEBHOOKS.md`

## Alcance

Cada disciplina cobra online en su propia cuenta de Mercado Pago. El administrador de la disciplina la vincula con un código enviado a su correo y una autorización OAuth en la pasarela. TuCuota guarda los tokens cifrados, los renueva solo y deja de iniciar cobros cuando la cuenta ya no autoriza. Los pagos que ya empezaron terminan con la cuenta con la que se crearon.

## Comportamiento implementado

### Vinculación (administrador de la disciplina)

1. `POST /api/payments/connection/challenges` envía un código de 6 dígitos al correo del administrador (E4: vence a los 10 minutos, un solo uso, 5 intentos, reenvío cada 60 s como mínimo y hasta 5 por hora; si se supera, `429`).
2. `POST /api/payments/connection/verify` valida el código y devuelve la URL de autorización de la pasarela con un `state` aleatorio de un solo uso, ligado a ese administrador y vigente 10 minutos. Sólo se guarda su hash.
3. La pasarela vuelve a `GET /api/payments/connection/callback`, que exige la sesión del mismo administrador. Se consume el `state` antes de llamar a la pasarela, se canjea el código y se consulta qué cuenta corresponde al token (E5). Si coincide, la nueva cuenta queda vigente y la anterior pasa a `Replaced`. El navegador vuelve a `/cobros-online?connection=linked` o con `connection_error=…`.
4. Se avisa por correo al administrador y a los superadministradores (aviso de seguridad), con la cuenta enmascarada.

Un retorno repetido, con `state` alterado, vencido o de otro administrador no cambia nada (`invalid_state`). Un rechazo en la pasarela devuelve `authorization_denied` y la cuenta anterior sigue vigente.

### Estado y desvinculación

- `GET /api/payments/connection` muestra la cuenta vigente (cuenta enmascarada, identificador del proveedor, vencimiento de la autorización) y la historia, sin tokens. Lo ven los administradores de la disciplina; el delegado del club no administra cuentas de disciplina.
- `POST /api/payments/connection/revoke` (con motivo) desvincula la cuenta: la disciplina deja de iniciar cobros online, pero los pagos en curso se siguen consultando y se imputan.

### Cobro con la cuenta de la disciplina

- Crear un checkout exige una cuenta vigente: sin ella responde `422 gateway_connection_unavailable` y el detalle previo del portal informa que la disciplina todavía no recibe pagos online.
- El checkout guarda la cuenta con la que se creó (`ConnectionId`, inmutable). Todas sus consultas usan esa cuenta, aunque la disciplina la cambie después (SPEC-017).
- Si la pasarela rechaza el token al crear el cobro, el checkout queda `Failed` (`gateway_connection_unauthorized`), las cuotas se liberan, la conexión se bloquea (`Revoked`, `provider_authorization_rejected`) y se avisa a los administradores de la disciplina y a los superadministradores. Si lo rechaza al consultar, el checkout sigue abierto con el error registrado; nunca se interpreta como rechazo del pago.

### Tokens (E6)

- Cifrados con ASP.NET Data Protection (propósito `TuCuota.Payments.GatewayTokens.v1`). Nunca llegan al frontend, a la auditoría ni a los logs.
- El procesador de R6.2 renueva cada ciclo los tokens que vencen dentro de 30 días. Si la pasarela rechaza la renovación (la cuenta desvinculó a TuCuota), la conexión se bloquea y se avisa. Si no responde, se reintenta en el ciclo siguiente; al vencer sin renovarse, la conexión pasa a `Expired`.

### Simulador

- `/simulador-pago/autorizar` reemplaza al inicio de sesión en Mercado Pago: se elige un identificador de cuenta y se autoriza o rechaza. Sólo vuelve a la URL de retorno de TuCuota.
- `POST /api/dev/gateway-simulator/oauth/sellers/{cuenta}/revoke` simula que la cuenta desvincula a TuCuota desde la pasarela.
- El simulador exige el token de la cuenta para crear y consultar cobros, igual que el proveedor real.

## Consistencia y seguridad

- `payments.connections` y `payments.connection_challenges` con RLS forzada por club y disciplina.
- Índice único parcial: una sola cuenta vigente por disciplina; dos activaciones simultáneas no dejan dos vigentes.
- Disparadores: la identidad de una conexión (club, disciplina, proveedor, cuenta, alta) no cambia; una conexión terminada no vuelve a cambiar; nada se borra. Un desafío no reutiliza su código ni su `state`.
- Auditoría de cada paso (código pedido, fallido, bloqueado y verificado; vinculación, reemplazo, desvinculación, bloqueo, renovación y vencimiento), sin tokens ni códigos.

## Evidencia

`OnlineCheckoutTests.EachDisciplineLinksItsReceivingAccountWithOtpAndOAuthAndStopsChargingWhenUnauthorized`, más las pruebas de R6.1 y R6.2, que ahora vinculan una cuenta por disciplina antes de cobrar:

- Vinculación completa con tokens cifrados en la base y avisos de seguridad.
- Código: 5 intentos fallidos bloquean el desafío; otro administrador no puede usarlo.
- Retorno OAuth rechazado, con `state` alterado, de otro administrador, repetido y hacia una URL ajena: sin cambios.
- Cambio de cuenta con un pago en curso: el pago se aprueba con la cuenta anterior y los nuevos usan la nueva.
- Desvinculación por el administrador: sin cobros nuevos, el pago en curso se imputa.
- Cuenta que desvincula a TuCuota desde la pasarela: intento fallido sin cobro, cuota liberada, conexión bloqueada y aviso.
- Renovación automática a 30 días del vencimiento y bloqueo cuando la renovación es rechazada.
- Conexiones terminadas inmutables en la base.

## Pendiente

- R6.4: adaptador de Mercado Pago (OAuth `auth.mercadopago.com.ar`, `/oauth/token`, `/users/me`) con credenciales de prueba (E14). Ahí se confirma con el sandbox cómo consultar un pago notificado por webhook: hoy la consulta se hace sin token de vendedor y en Mercado Pago probablemente haga falta el de la cuenta, usando el `user_id` que trae la notificación.
- Antes de Producción: persistir el llavero de Data Protection fuera del contenedor y protegerlo con una clave administrada. Sin eso, un reinicio invalida los tokens guardados y obliga a vincular de nuevo.
- R6.5: los estados `Suspended`/`Blocked` por fallas temporales y el monitoreo cada 15 minutos (E7) amplían los estados de esta conexión.
