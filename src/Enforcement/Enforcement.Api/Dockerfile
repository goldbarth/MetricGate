# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Copy solution and all project files first (layer cache for restore)
COPY MetricGate.slnx ./
COPY src/Enforcement/Enforcement.Api/Enforcement.Api.csproj                         src/Enforcement/Enforcement.Api/
COPY src/Enforcement/Enforcement.Application/Enforcement.Application.csproj         src/Enforcement/Enforcement.Application/
COPY src/Enforcement/Enforcement.Domain/Enforcement.Domain.csproj                   src/Enforcement/Enforcement.Domain/
COPY src/Enforcement/Enforcement.Infrastructure/Enforcement.Infrastructure.csproj   src/Enforcement/Enforcement.Infrastructure/
COPY src/Enforcement/Enforcement.Contracts/Enforcement.Contracts.csproj             src/Enforcement/Enforcement.Contracts/

# Restore only Enforcement projects
RUN dotnet restore src/Enforcement/Enforcement.Api/Enforcement.Api.csproj

# Copy source and publish
COPY src/Enforcement/ src/Enforcement/
RUN dotnet publish src/Enforcement/Enforcement.Api/Enforcement.Api.csproj \
    -c Release \
    -o /app/publish

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# curl is used by the Docker Compose healthcheck to probe /health
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# Non-root user for security
RUN groupadd --system appgroup && useradd --system --gid appgroup appuser
USER appuser

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "Enforcement.Api.dll"]
