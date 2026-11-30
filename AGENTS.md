# Repository Guidelines

## Estado y estructura

Sistema Tu Cuota es un monolito modular .NET 10 con API, Worker, frontend React/TypeScript y PostgreSQL. R0 y R1 están cerrados; R2 avanza sólo mediante cortes explícitamente aprobados.

- `src/Modules/`: módulos con propiedad exclusiva de datos.
- `src/TuCuota.Api`, `src/TuCuota.Worker` y `src/TuCuota.BuildingBlocks`: hosts y componentes transversales.
- `frontend/`: SPA Vite y cliente generado desde OpenAPI 3.1.
- `tests/`: arquitectura e integración con PostgreSQL real.
- `docs/`: DEC, RN, CON, SPEC, ACCEPTANCE, ADR, roadmap y evidencia de incrementos.
- `sources/`: fuentes privadas ignoradas por Git.

## Descubrimiento y precedencia

Preferir las herramientas del grafo de código para símbolos, llamadas y arquitectura. Usar `rg` para literales, configuración y documentos cuando el grafo sea insuficiente.

Leer primero `README.md`. Para cambios funcionales aplicar, en orden: `baseline-v1`; DEC/RN/CON con CON-011; SPEC y ACCEPTANCE; ADR; cierre arquitectónico; roadmap; evidencia del incremento; estas instrucciones.

No resolver contradicciones materiales por presunción ni declarar completa una SPEC con evidencia parcial.

## Comandos

```powershell
dotnet build TuCuota.slnx --configuration Release
dotnet test TuCuota.slnx --configuration Release --no-build --no-restore
cd frontend
npm run generate:client
npm run build
```

Las pruebas de integración requieren Docker. Mantener sincronizados migraciones, OpenAPI, cliente generado, auditoría, pruebas y documentación.

## Estilo y seguridad

Usar UTF-8, terminología normativa en español e identificadores exactos como DEC-170, RN-0001 y CON-011. Mantener autorización en backend, aislamiento EF/RLS, sesiones revocables, antiforgery, logs sin secretos y auditoría transaccional.

No habilitar Producción, infraestructura productiva, datos reales, secretos productivos ni dinero real. No relajar controles de seguridad, aislamiento, pruebas o licencias para hacer pasar CI. No fusionar un PR sin autorización explícita.
