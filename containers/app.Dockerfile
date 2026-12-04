# R6.8 — Imagen única para el entorno de prueba publicado (Railway): la API sirve también la SPA compilada.
# En Desarrollo se sigue usando compose.yml (api + web con nginx). Producción no está habilitada (DEC-170).
FROM node:26.13.1-alpine@sha256:6bd9ab43c0ec0190ca7b2d193906cb8b7edf6e7f4afa43ddeccd6452710bffb5 AS web
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ .
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS build
WORKDIR /src
COPY . .
RUN dotnet restore TuCuota.slnx --locked-mode
RUN dotnet publish src/TuCuota.Api/TuCuota.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled-extra@sha256:c8dd08a50d8ffd19bd8da72edee05a7ac15b486a5b1869cf46fdb370bf1fbc76
WORKDIR /app
COPY --from=build --chown=app:app /app .
COPY --from=web --chown=app:app /src/dist ./frontend
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    TuCuota__Web__Root=/app/frontend
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "TuCuota.Api.dll"]
