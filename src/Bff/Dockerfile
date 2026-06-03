# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo

# Copy solution and the project file first (layer cache for restore)
COPY MetricGate.slnx ./
COPY src/Bff/Bff.csproj src/Bff/

# Restore only the BFF project (no test/benchmark projects needed)
RUN dotnet restore src/Bff/Bff.csproj

# Copy source and publish
COPY src/Bff/ src/Bff/
RUN dotnet publish src/Bff/Bff.csproj \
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

ENTRYPOINT ["dotnet", "Bff.dll"]
