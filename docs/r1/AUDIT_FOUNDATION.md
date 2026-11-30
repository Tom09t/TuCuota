# R1 — Fundación de auditoría funcional

**Estado:** cerrado para R1
**Alcance:** evidencia funcional reutilizable; sin eventos de negocio, datos reales ni dinero real

## Resultado del corte

- Sobre común con identificador, instante UTC, actor, tipo de actor, sesión, club, disciplina opcional, módulo, acción, recurso, resultado, motivo, valores permitidos anterior y nuevo, correlación, causalidad, canal y versión de esquema.
- Persistencia PostgreSQL separada de logs, métricas y trazas.
- RLS habilitada y forzada por club, con denegación por defecto sin contexto de tenant.
- Rol normal limitado a consulta e inserción: no puede actualizar ni eliminar auditorías.
- Prueba de atomicidad: si falla la auditoría obligatoria, el cambio auditado se revierte en la misma transacción.
- Índices por club/instante y correlación para consultas técnicas autorizadas.

## Límites

Este corte no inventa actores, permisos, acciones o payloads funcionales. Tampoco incorpora consulta global, retención, borrado privilegiado, exportación, WORM, firma criptográfica ni eventos de módulos financieros.

Los campos JSON admiten sólo valores seleccionados y tipados por cada módulo futuro; no autorizan volcar entidades completas. Continúan prohibidos contraseñas, hashes, OTP, cookies, tokens, secretos, datos completos de tarjeta, cadenas de conexión, headers de autorización y webhooks sin sanitizar.

No se habilitan datos personales u operativos reales, Producción, proveedores financieros ni dinero real.

## Trazabilidad

- ADR-0013 como decisión principal; ADR-0008, ADR-0010 y ADR-0011 para PostgreSQL, tenant y atomicidad.
- Gate R1: auditoría como componente transversal reutilizable.
- Base transversal de SPEC-001, SPEC-030, SPEC-032 y SPEC-034, sin declarar sus ACCEPTANCE cumplidas.
- DEC y RN vigentes se aplican bajo la precedencia de CON-011.
- DEC-170 permanece bloqueante para dinero real.
