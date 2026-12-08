
# =========================
# Stage 1: Build & Publish
# =========================
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy source code
COPY . .

# Restore dependencies
RUN dotnet restore "./BlueMoonApartementManagementConsole/BlueMoonApartementManagementConsole/BlueMoonApartementManagementConsole.csproj"

# Publish application
RUN dotnet publish "./BlueMoonApartementManagementConsole/BlueMoonApartementManagementConsole/BlueMoonApartementManagementConsole.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore


# =========================
# Stage 2: Runtime
# =========================
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

COPY --from=build /app/publish .

# Render uses PORT (normally 10000)
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 10000

# Bind to all network interfaces and Render's assigned port
CMD ["sh", "-c", "exec dotnet BlueMoonApartementManagementConsole.dll --urls http://0.0.0.0:${PORT:-10000}"]
