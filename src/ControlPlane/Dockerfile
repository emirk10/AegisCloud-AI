# =============================================================================
# AegisCloud AI - Control Plane API (.NET 8) Multi-Stage Non-Root Dockerfile
# =============================================================================

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY AegisCloud.ControlPlane.Domain/AegisCloud.ControlPlane.Domain.csproj AegisCloud.ControlPlane.Domain/
COPY AegisCloud.ControlPlane.Application/AegisCloud.ControlPlane.Application.csproj AegisCloud.ControlPlane.Application/
COPY AegisCloud.ControlPlane.Infrastructure/AegisCloud.ControlPlane.Infrastructure.csproj AegisCloud.ControlPlane.Infrastructure/
COPY AegisCloud.ControlPlane.Api/AegisCloud.ControlPlane.Api.csproj AegisCloud.ControlPlane.Api/

RUN dotnet restore AegisCloud.ControlPlane.Api/AegisCloud.ControlPlane.Api.csproj

COPY AegisCloud.ControlPlane.Domain/ AegisCloud.ControlPlane.Domain/
COPY AegisCloud.ControlPlane.Application/ AegisCloud.ControlPlane.Application/
COPY AegisCloud.ControlPlane.Infrastructure/ AegisCloud.ControlPlane.Infrastructure/
COPY AegisCloud.ControlPlane.Api/ AegisCloud.ControlPlane.Api/

RUN dotnet publish AegisCloud.ControlPlane.Api/AegisCloud.ControlPlane.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish ./

# Zero-Trust discipline: run container as built-in non-root user
USER $APP_UID
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080

ENTRYPOINT ["dotnet", "AegisCloud.ControlPlane.Api.dll"]
