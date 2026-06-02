# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Copy solution and all project files first (layer cache for restore)
COPY MetricGate.slnx ./
COPY src/Plans/Plans.Api/Plans.Api.csproj                         src/Plans/Plans.Api/
COPY src/Plans/Plans.Application/Plans.Application.csproj         src/Plans/Plans.Application/
COPY src/Plans/Plans.Domain/Plans.Domain.csproj                   src/Plans/Plans.Domain/
COPY src/Plans/Plans.Infrastructure/Plans.Infrastructure.csproj   src/Plans/Plans.Infrastructure/
COPY src/Plans/Plans.Contracts/Plans.Contracts.csproj             src/Plans/Plans.Contracts/

# Restore only Plans projects (no test/benchmark projects needed)
RUN dotnet restore src/Plans/Plans.Api/Plans.Api.csproj

# Copy source and publish
COPY src/Plans/ src/Plans/
RUN dotnet publish src/Plans/Plans.Api/Plans.Api.csproj \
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

ENTRYPOINT ["dotnet", "Plans.Api.dll"]
