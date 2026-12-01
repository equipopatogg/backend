FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props nuget.config ./
COPY Pactogg.Api/Pactogg.Api.csproj Pactogg.Api/
# Solo Linux x64: sin las librerías nativas de Windows y macOS (2026-11-13: el disco de las instancias se llenó).
RUN dotnet restore Pactogg.Api/Pactogg.Api.csproj -r linux-x64
COPY Pactogg.Api/ Pactogg.Api/
RUN dotnet publish Pactogg.Api/Pactogg.Api.csproj -c Release -r linux-x64 --self-contained false -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
# Parches de seguridad del sistema base que la imagen base aún no incluye (2026-11-27: CVE-2025-6020 en libpam, HIGH).
RUN apt-get update \
    && apt-get upgrade -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*
# Las imágenes de .NET 10 usan Ubuntu 24.04: groupadd/useradd vienen en la base (adduser no).
RUN groupadd --system --gid 1001 pactogg \
    && useradd --system --uid 1001 --gid pactogg --no-create-home --shell /usr/sbin/nologin pactogg
COPY --from=build --chown=pactogg:pactogg /app/publish ./
USER pactogg
EXPOSE 8080
ENTRYPOINT ["dotnet", "Pactogg.Api.dll"]
