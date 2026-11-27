# syntax=docker/dockerfile:1

# ---- Build ----
# Runs on the build machine's own architecture. `dotnet publish` output is portable, so the same
# build is used for both amd64 and arm64 images (no slow emulation).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so this layer is cached until a project file changes.
COPY BeerHere/BeerHere/BeerHere.csproj                         BeerHere/BeerHere/
COPY BeerHere/BeerHere.Client/BeerHere.Client.csproj           BeerHere/BeerHere.Client/
COPY BeerHere/BeerHere.Application/BeerHere.Application.csproj BeerHere/BeerHere.Application/
COPY BeerHere/BeerHere.Domain/BeerHere.Domain.csproj           BeerHere/BeerHere.Domain/
COPY BeerHere/BeerHere.Infrastructure/BeerHere.Infrastructure.csproj BeerHere/BeerHere.Infrastructure/
RUN dotnet restore BeerHere/BeerHere/BeerHere.csproj

COPY BeerHere/ BeerHere/
RUN dotnet publish BeerHere/BeerHere/BeerHere.csproj --configuration Release --no-restore --output /app

# Empty data folder owned by the app's user (1654 is the non-root user in the .NET images).
RUN mkdir -p /data/keys && chown -R 1654:1654 /data

# ---- Run ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
COPY --from=build --chown=1654:1654 /data /data

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    ConnectionStrings__Default="Data Source=/data/beerhere.db" \
    DataProtection__KeysPath=/data/keys

# The database and the login-cookie keys live here. Mount a volume, or they are lost with the container.
VOLUME /data
EXPOSE 8080
USER 1654

ENTRYPOINT ["dotnet", "BeerHere.dll"]
