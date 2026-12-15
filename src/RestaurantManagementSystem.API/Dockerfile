
# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy project files
COPY src/RestaurantManagementSystem.Domain/RestaurantManagementSystem.Domain.csproj src/RestaurantManagementSystem.Domain/
COPY src/RestaurantManagementSystem.Application/RestaurantManagementSystem.Application.csproj src/RestaurantManagementSystem.Application/
COPY src/RestaurantManagementSystem.Infrastructure/RestaurantManagementSystem.Infrastructure.csproj src/RestaurantManagementSystem.Infrastructure/
COPY src/RestaurantManagementSystem.API/RestaurantManagementSystem.API.csproj src/RestaurantManagementSystem.API/

# Restore dependencies
RUN dotnet restore src/RestaurantManagementSystem.API/RestaurantManagementSystem.API.csproj

# Copy source code
COPY src/ src/

# Publish API
WORKDIR /src/src/RestaurantManagementSystem.API

RUN dotnet publish RestaurantManagementSystem.API.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

ENTRYPOINT ["dotnet", "RestaurantManagementSystem.API.dll"]
