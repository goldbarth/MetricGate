# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Copy solution and all project files first (layer cache for restore)
COPY MetricGate.slnx ./
COPY src/Usage/Usage.Api/Usage.Api.csproj                       src/Usage/Usage.Api/
COPY src/Usage/Usage.Application/Usage.Application.csproj        src/Usage/Usage.Application/
COPY src/Usage/Usage.Domain/Usage.Domain.csproj                 src/Usage/Usage.Domain/
COPY src/Usage/Usage.Infrastructure/Usage.Infrastructure.csproj src/Usage/Usage.Infrastructure/
COPY src/Usage/Usage.Contracts/Usage.Contracts.csproj           src/Usage/Usage.Contracts/

# Restore only Usage projects
RUN dotnet restore src/Usage/Usage.Api/Usage.Api.csproj

# Copy source and publish
COPY src/Usage/ src/Usage/
RUN dotnet publish src/Usage/Usage.Api/Usage.Api.csproj \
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

ENTRYPOINT ["dotnet", "Usage.Api.dll"]
