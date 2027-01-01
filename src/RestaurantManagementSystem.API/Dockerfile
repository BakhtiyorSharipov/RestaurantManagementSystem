
# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Install EF Core CLI
RUN dotnet tool install --global dotnet-ef --version 10.0.16

ENV PATH="${PATH}:/root/.dotnet/tools"

# Copy project files
COPY src/RestaurantManagementSystem.Domain/RestaurantManagementSystem.Domain.csproj src/RestaurantManagementSystem.Domain/
COPY src/RestaurantManagementSystem.Application/RestaurantManagementSystem.Application.csproj src/RestaurantManagementSystem.Application/
COPY src/RestaurantManagementSystem.Infrastructure/RestaurantManagementSystem.Infrastructure.csproj src/RestaurantManagementSystem.Infrastructure/
COPY src/RestaurantManagementSystem.API/RestaurantManagementSystem.API.csproj src/RestaurantManagementSystem.API/

# Share packages with publish and migration bundling across builds.
RUN --mount=type=cache,id=rms-nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet restore src/RestaurantManagementSystem.API/RestaurantManagementSystem.API.csproj -p:Configuration=Release

# Copy source code
COPY src/RestaurantManagementSystem.Domain/ src/RestaurantManagementSystem.Domain/
COPY src/RestaurantManagementSystem.Application/ src/RestaurantManagementSystem.Application/
COPY src/RestaurantManagementSystem.Infrastructure/ src/RestaurantManagementSystem.Infrastructure/
COPY src/RestaurantManagementSystem.API/ src/RestaurantManagementSystem.API/

# Publish API
WORKDIR /src/src/RestaurantManagementSystem.API

# Allow implicit restore if BuildKit evicted packages but kept the restore layer.
RUN --mount=type=cache,id=rms-nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet publish RestaurantManagementSystem.API.csproj \
    -c Release \
    -o /app/publish

# Use the shared .NET runtime in the final ASP.NET image.
WORKDIR /src

RUN --mount=type=cache,id=rms-nuget,target=/root/.nuget/packages,sharing=locked \
    dotnet ef migrations bundle \
    --no-build \
    --project src/RestaurantManagementSystem.Infrastructure \
    --startup-project src/RestaurantManagementSystem.API \
    --context RestaurantDbContext \
    --configuration Release \
    --target-runtime linux-x64 \
    --output /app/efbundle

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app

COPY --from=build /app/publish .

COPY --from=build --chmod=0755 /app/efbundle /app/efbundle
COPY --chmod=0755 src/RestaurantManagementSystem.API/docker-entrypoint.sh /app/docker-entrypoint.sh

# Keep the uploads folder empty: restore requires a new uploads volume to be empty.
# The API creates its subfolders at startup.
RUN mkdir -p /app/wwwroot/uploads \
    && chown -R app:app /app/wwwroot

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

# Manager offers the owner password reset only for images that support --reset-owner.
LABEL org.rms.owner-reset="1"

# The entrypoint fixes upload ownership, then runs the API as "app" (not root).
ENTRYPOINT ["/app/docker-entrypoint.sh"]
