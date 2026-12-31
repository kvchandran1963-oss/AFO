# Stage 1: Build & Publish Ofa.Api (.NET 8)
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy solution and project files first for Docker layer caching
COPY Ofa.sln Directory.Build.props ./
COPY src/Ofa.Domain/Ofa.Domain.csproj src/Ofa.Domain/
COPY src/Ofa.Common/Ofa.Common.csproj src/Ofa.Common/
COPY src/Ofa.Application/Ofa.Application.csproj src/Ofa.Application/
COPY src/Ofa.Infrastructure/Ofa.Infrastructure.csproj src/Ofa.Infrastructure/
COPY src/Ofa.Api/Ofa.Api.csproj src/Ofa.Api/
COPY tests/Ofa.UnitTests/Ofa.UnitTests.csproj tests/Ofa.UnitTests/

RUN dotnet restore src/Ofa.Api/Ofa.Api.csproj

# Copy source and publish
COPY src/ src/
RUN dotnet publish src/Ofa.Api/Ofa.Api.csproj -c Release -o /app/publish --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV EnableSwagger=true

EXPOSE 8080
CMD ["sh", "-c", "ASPNETCORE_URLS=http://0.0.0.0:${PORT:-8080} dotnet Ofa.Api.dll"]
