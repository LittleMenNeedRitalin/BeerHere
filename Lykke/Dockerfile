# syntax=docker/dockerfile:1
# Build from this folder:  docker build -t lykke-web Lykke
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Lykke.Web/Lykke.Web.csproj Lykke.Web/
RUN dotnet restore Lykke.Web/Lykke.Web.csproj
COPY Lykke.Web/ Lykke.Web/
RUN dotnet publish Lykke.Web/Lykke.Web.csproj --configuration Release --output /app --no-restore
RUN mkdir -p /data/keys && chown -R 1654:1654 /data

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
COPY --from=build --chown=1654:1654 /data /data
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    Lykke__ContentFile=/data/lykke-content.json \
    DataProtection__KeysPath=/data/keys
VOLUME /data
EXPOSE 8080
USER 1654
ENTRYPOINT ["dotnet", "Lykke.Web.dll"]
