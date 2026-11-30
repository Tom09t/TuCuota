FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS build
WORKDIR /src
COPY . .
RUN dotnet restore TuCuota.slnx --locked-mode
RUN dotnet publish src/TuCuota.Worker/TuCuota.Worker.csproj \
    --configuration Release \
    --no-restore \
    --output /app \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0.15-noble-chiseled-extra@sha256:b003a2c0159d1791db7c310a90183fa3348d45dec848f665d8bd572ecc701a83
WORKDIR /app
COPY --from=build --chown=app:app /app .
ENV DOTNET_EnableDiagnostics=0
USER app
ENTRYPOINT ["dotnet", "TuCuota.Worker.dll"]
