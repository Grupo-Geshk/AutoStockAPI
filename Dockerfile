# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restaurar primero (capa en caché mientras no cambien los proyectos)
COPY global.json Directory.Build.props Directory.Packages.props AutoStock.slnx ./
COPY src/AutoStock.Domain/AutoStock.Domain.csproj src/AutoStock.Domain/
COPY src/AutoStock.Application/AutoStock.Application.csproj src/AutoStock.Application/
COPY src/AutoStock.Infrastructure/AutoStock.Infrastructure.csproj src/AutoStock.Infrastructure/
COPY src/AutoStock.Api/AutoStock.Api.csproj src/AutoStock.Api/
RUN dotnet restore src/AutoStock.Api/AutoStock.Api.csproj

COPY src/ src/
RUN dotnet publish src/AutoStock.Api/AutoStock.Api.csproj -c Release -o /out --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0

# QuestPDF/SkiaSharp necesita libfontconfig1 (la fuente Lato viene con QuestPDF).
# tzdata: hora de Panamá para el panel.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 tzdata \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /out .

ENV ASPNETCORE_URLS=http://+:8080 \
    TZ=America/Panama
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "AutoStock.Api.dll"]
