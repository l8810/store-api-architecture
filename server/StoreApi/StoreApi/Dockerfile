# ── Stage 1: Build ────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files first — Docker caches this layer and skips restore if .csproj didn't change
COPY ["StoreApi/StoreApi.csproj", "StoreApi/"]
COPY ["StoreApi.Tests/StoreApi.Tests.csproj", "StoreApi.Tests/"]
COPY ["StoreApi.sln", "."]
RUN dotnet restore "StoreApi/StoreApi.csproj"

# Copy all remaining source files
COPY . .

# Publish the API in Release mode to /app/publish
WORKDIR /src/StoreApi
RUN dotnet publish "StoreApi.csproj" -c Release -o /app/publish --no-restore

# ── Stage 2: Runtime ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "StoreApi.dll"]
