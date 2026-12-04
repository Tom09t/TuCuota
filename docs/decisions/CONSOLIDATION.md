# Registro de consolidación — ronda cerrada

20 CON aprobadas y una descartada en la ronda cerrada; CON-022 a CON-024 se agregaron el 2026-12-04 por pedido de Tomi tras probar la aplicación localmente. Registro reconstruido de las decisiones de la conversación de consolidación; no constituye auditoría integral.

## CON-001 — Aprobada, opción C

Conservar IDs originales, versiones vigentes e historial; no renumerar. Solo reglas vigentes en especificaciones; contradicciones no resueltas requieren aprobación.

## CON-002 — Aprobada, opción C

Reglas complementarias RN-C independientes, vinculadas a decisiones originales; no introducir funcionalidades sin aprobación.

## CON-003 — Aprobada, opción A

Aprobar RN-C001–005 para DEC-031: tres modalidades de beneficio individual, importe fijo, porcentaje y beca reutilizable.

## CON-004 — Aprobada, opción A

RN-0001–0006 preliminares pasan a PRE-RN-0001–0006; prevalecen las formales. RN-0404–0411: prevalece la corrección DEC-061; conservar versiones previas.

## CON-005 — Aprobada, opción B

El delegado general puede crear, modificar y desactivar administradores de disciplina de su club después de que el superadministrador cree el primero. Administradores de disciplina gestionan los de su disciplina. Delegado solo lectura sobre jugadores, cuotas y pagos.

## CON-006 — Aprobada, opción C

Proteger último administrador activo de disciplina: delegado y administradores no pueden desactivarlo; superadministrador puede excepcionalmente con justificación y auditoría de actor, fecha, disciplina, cuenta y motivo.

## CON-007 — Aprobada, opción A

Solo superadministrador restaura administración cuando no queda administrador activo; delegado recupera permisos tras restauración. No desactivar disciplina automáticamente ni perder datos.

## CON-008 — Aprobada, opción A

Superadministrador y delegado general modifican identidad visual institucional; administradores de disciplina no. Auditar y reflejar en portal público y administrativo. DEC-012.

## CON-009 — Aprobada, opción A

Delegado solo lectura sobre devoluciones, costos y autorizaciones financieras; no aprueba, rechaza ni compromete fondos. Administradores de disciplina conservan facultades aprobadas; costos de plataforma exclusivos del superadministrador. DEC-021/151.

## CON-010 — Aprobada, opción A

Relevamiento formal prevalece sobre PRE-RN-0001–0006; verificar cobertura, sin nuevas RN complementarias por esta corrección.

## CON-011 — Aprobada, opción C

Precedencia por alcance: CON aprobada, corrección explícita aprobada, excepción específica, regla original vigente. Reglas compatibles se complementan. PRD y especificaciones no cambian requisitos; consultar contradicciones materiales no resueltas.

## CON-012 — Aprobada, opción C

Proteger último delegado activo: otros delegados no pueden desactivarlo; superadministrador excepcionalmente con justificación auditada y único habilitado para restaurar. Club y disciplinas continúan; preservar historial. DEC-022.

## CON-013 — Aprobada, opción C

Baja lógica de jugador exclusivamente por disciplina, sin baja simultánea de todas las disciplinas. Administrador en su ámbito, delegado solo lectura. Preservar historial y otras inscripciones. Sustituye RN-0099, DEC-018.

## CON-014 — Aprobada, opción B

Club inactivo puede recibir pagos de cuotas preexistentes; no genera nuevas cuotas. Preservar historial y reactivar sin retroactivos. Sustituye RN-0014.

## CON-015 — Aprobada, opción B

Tres modalidades de beneficio pueden aplicarse al mes actual impago o siguiente, a elección del administrador autorizado. No modificar meses anteriores ni cuotas pagadas mediante esta operación. Historial y un beneficio activo por inscripción; cambios de base de categoría desde mes siguiente. DEC-030/031/034.

## CON-016 — Aprobada, opción B

Recalcular recargos porcentuales sobre importe actualizado por beneficio; conservar política histórica, vencimiento, gracia, mora acumulada y recargos fijos; registrar importes antes y después. DEC-034/043/045.

## CON-017 — Aprobada, opción B

Cada cuota cancelada por pasarela cuenta como un pago para mínimo comercial, incluso en checkout agrupado. Excluir pagos externos y rechazados; mantener comisión y período mensual. DEC-046/047/049/058/059.

## CON-018 — Aprobada, opción C

Devolución total confirmada de cuota descuenta del período original si abierto; si cerrado, ajuste en período abierto sin modificar directamente liquidación cerrada. Trazabilidad pago, cuota, devolución y ajuste.

## CON-019 — Aprobada, opción C

Contracargo pendiente mantiene cómputo; disputa ganada lo conserva; reversión definitiva total descuenta según CON-018. Ajustes auditados e idempotentes.

## CON-020 — Descartada

No habilitar devoluciones voluntarias por fracciones arbitrarias de cuotas. RN-1423 y RN-1568 ya lo prohíben. No introduce requisito ni resuelve contracargos parciales.

## CON-021 — Aprobada, opción A

Ajustes comerciales durante período de gracia se registran sin penalización ni traslado posterior para penalizar. Conservar historial.

## CON-022 — Aprobada el 2026-12-04 (ingreso sin club)

El ingreso administrativo pide sólo correo y contraseña; el sistema determina club, disciplina y rol. Si la contraseña es válida para más de una cuenta del mismo correo (clubes distintos o superadministración), el usuario elige con cuál entrar; las opciones se muestran sólo después de validar la contraseña. La recuperación de contraseña también se pide sólo con el correo. Modifica SPEC-001 en autenticación; el correo sigue siendo único dentro de cada club y las cuentas siguen siendo independientes.

## CON-023 — Aprobada el 2026-12-04 (alta de club con disciplinas)

El superadministrador crea el club junto con sus disciplinas, el administrador del club (delegado general) y el administrador de cada disciplina, en una sola operación atómica. Los flujos posteriores para agregar disciplinas y administradores se conservan.

## CON-024 — Aprobada el 2026-12-04 (mínimo porcentual y cargo por faltantes)

El mínimo mensual se expresa como porcentaje del total de cuotas pagadas en el mes por cualquier medio; ese porcentaje debe cobrarse por la plataforma (100 pagadas con 80% ⇒ 80 por plataforma, redondeando hacia arriba). El cargo es la cantidad faltante × importe promedio de las cuotas pagadas del mes (sin recargos) × 5%, porcentaje configurable por contrato. Reemplaza las modalidades fija y por faltante de SPEC-005/SPEC-006. CON-017 sigue vigente para qué cuenta como pago por plataforma; los pagos externos suman sólo al total base. Decisiones de Tomi: promedio de cuotas pagadas del mes (opción A).

## CON-025 — Aprobada el 2026-12-04 (gestión de administradores y slugs automáticos)

El superadministrador ve en una sola lista todos los administradores de club y de disciplina de todos los clubes, y puede agregarlos en cualquier momento (no sólo el primero), restablecer su contraseña temporal, darlos de baja y reactivarlos, siempre con motivo auditado; cada cambio revoca las sesiones abiertas de esa cuenta. El identificador (slug) de una disciplina se genera desde su nombre sin que quien administra lo escriba; si se repite, se agrega un sufijo. Ingreso y recuperación de contraseña se muestran en pantallas separadas.

## CON-026 — Aprobada el 2026-12-04 (padrón, responsables en el alta y tablero en dos vistas)

Se elimina la participación ocasional: cada inscripción tiene una única categoría y el jugador no registra participaciones en otras categorías; el cambio formal de categoría (SPEC-002) se conserva. Los responsables dejan de ser una sección aparte: al inscribir un jugador se pueden cargar uno o más responsables (nombre y correo) en la misma operación atómica. Si no se carga ninguno, el correo del jugador es obligatorio y el propio jugador queda como contacto del portal (DNI + código al correo, SPEC-016). Una inscripción activa no puede quedar sin vínculo vigente: no se revoca el último. El padrón se muestra como un cuadro paginado y filtrable, con la acción "Inscribir jugadores" que abre una pantalla de alta sin listado. El tablero financiero se divide en "Mes actual" (sin filtros) e "Histórico" (rango desde/hasta y categoría). Pedido de Tomi tras probar la versión local.

## CON-027 — Aprobada el 2026-12-04 (responsables editables, eliminar con advertencia y cuotas al reactivar)

En el padrón, la columna de responsables muestra "Activo" (tiene al menos un contacto vigente) o "Inactivo" (no tiene); Inactivo ofrece agregar responsables y Activo despliega la lista para editarlos o eliminarlos. "Revocar" pasa a llamarse "Eliminar": el responsable deja de tener acceso y el registro se conserva para auditoría. Se puede eliminar el último responsable (el jugador queda Inactivo para el portal), lo que deja sin efecto la regla de último vínculo de CON-026. Toda acción destructiva pide confirmación con una advertencia. Editar el correo de un responsable reemplaza el vínculo por uno nuevo; editar sólo el nombre lo actualiza. Un jugador puede inactivarse o eliminarse. Al inactivarlo se conserva la cuota del mes si ya fue generada; al reactivarlo, si la generación del mes ya corrió, se le genera la cuota del mes de reactivación y sigue normalmente. Eliminar sólo se permite si la inscripción nunca tuvo cuotas; si tiene, el sistema lo rechaza y ofrece inactivar (decisión de Tomi, opción B). Como el padrón conserva auditoría inmutable, la eliminación quita al jugador del padrón y revoca sus responsables, dejando sólo el rastro de auditoría; si se lo vuelve a inscribir se recupera la inscripción. Los jugadores inactivos se listan en una sección propia desde la que se reactivan. La disciplina se muestra en el encabezado de la ficha y en el perfil de la cuenta. Pedido de Tomi.

## CON-028 — Aprobada el 2026-12-04 (identidad visual en el portal del club)

El portal público del club (`/portal/{slug}`, antes y después de ingresar) aplica la identidad visual configurada: escudo y nombre visible en el encabezado, color principal en botones, enlaces, foco y acentos, y color secundario en la franja del encabezado. Funciona en modo claro y oscuro: cuando un color no alcanza contraste suficiente con el fondo o con su texto (4,5:1), se aclara u oscurece manteniendo el tono, y el texto sobre él elige claro u oscuro según contraste. Si el escudo no carga o no está configurado, se muestra sólo el nombre. El panel administrativo conserva la paleta de TuCuota. Pedido de Tomi.

## CON-029 — Aprobada el 2026-12-04 (escudo subido como archivo)

El escudo del club deja de cargarse como URL externa: el delegado (o la superadministración) sube una imagen PNG, JPG o SVG de hasta 512 KB que TuCuota guarda y publica en `/api/public/clubs/{slug}/logo`. El tipo se valida por el contenido del archivo y no por su nombre. Por seguridad, un SVG que contenga scripts, manejadores de eventos, `javascript:`, entidades, referencias externas u objetos embebidos se rechaza, y toda imagen se entrega con `nosniff` y una política de contenido aislada. Reemplazar o quitar el escudo queda auditado con su huella anterior y nueva. La portada sigue siendo una URL HTTPS opcional. Pedido de Tomi.

## CON-030 — Aprobada el 2026-12-04 (perfil del pagador en el portal)

Después de validar DNI + código OTP (que se mantiene tal como en SPEC-016, D1–D3), el pagador ve un perfil: encabezado con su nombre completo y, si él mismo es el jugador, su DNI; si paga por otros jugadores, se listan con nombre y DNI. El perfil se divide en dos pestañas: **Cuotas a pagar** (sólo cuotas pendientes o vencidas, con el flujo de selección y pago vigente) y **Mis facturas** (pagos confirmados y no revertidos que cancelaron cuotas de sus jugadores con vínculo vigente, externos u online, con detalle por cuota, cargo de servicio online cuando lo pagó él mismo e impresión). Los comprobantes no son facturas fiscales. Expuesto en `GET /api/portal/receipts`; cada comprobante muestra sólo las imputaciones de jugadores del pagador (AC-016-16). Pedido de Tomi.
