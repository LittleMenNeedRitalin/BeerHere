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
# No --no-restore: packages are resolved again in the same step as the publish (cheap, they are cached above).
RUN dotnet publish BeerHere/BeerHere/BeerHere.csproj --configuration Release --output /app

# Without blazor.web.js no interactive page works (map, friends search, ...) but the site still starts,
# so fail the build loudly instead of shipping a half-working image.
RUN test -f /app/wwwroot/_framework/blazor.web.js || { \
      echo "ERROR: blazor.web.js is missing from the publish output."; \
      echo "--- /app/wwwroot/_framework:"; ls -la /app/wwwroot/_framework; \
      echo "--- SDK:"; dotnet --version; dotnet --list-runtimes; \
      exit 1; }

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
    DataProtection__KeysPath=/data/keys \
    WebPush__KeyStorePath=/data \
    Quiz__StateFile=/data/quiz-state.json \
    Quiz__LibraryFile=/data/quizzes.json \
    Quiz__VenueFile=/data/venues.json \
    Quiz__HistoryFile=/data/quiz-history.json \
    Shorts__Directory=/data/shorts

# The database and the login-cookie keys live here. Mount a volume, or they are lost with the container.
VOLUME /data
EXPOSE 8080
USER 1654

ENTRYPOINT ["dotnet", "BeerHere.dll"]
