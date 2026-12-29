# syntax=docker/dockerfile:1
# Build from the repository root: docker build -f docker/backend/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /src/backend
COPY backend/global.json backend/Directory.Build.props ./
COPY backend/src/DynaRes.Domain/DynaRes.Domain.csproj src/DynaRes.Domain/
COPY backend/src/DynaRes.Application/DynaRes.Application.csproj src/DynaRes.Application/
COPY backend/src/DynaRes.Infrastructure/DynaRes.Infrastructure.csproj src/DynaRes.Infrastructure/
COPY backend/src/DynaRes.Api/DynaRes.Api.csproj src/DynaRes.Api/
RUN dotnet restore src/DynaRes.Api/DynaRes.Api.csproj -a "$TARGETARCH"
COPY shared/ /src/shared/
COPY backend/src/ src/
# Publishing for one architecture leaves out native libraries for other platforms.
RUN dotnet publish src/DynaRes.Api/DynaRes.Api.csproj -c Release -a "$TARGETARCH" --no-self-contained --no-restore \
      -o /out/api /p:UseAppHost=false \
    && rm -f /out/api/appsettings.Development.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0
WORKDIR /app
COPY --from=build /out/api/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "DynaRes.Api.dll"]
