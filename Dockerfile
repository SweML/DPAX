# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS backend-build
WORKDIR /src
COPY src/Dpax/Dpax.csproj src/Dpax/
COPY src/Dpax.NuGet/Dpax.NuGet.csproj src/Dpax.NuGet/
COPY src/Dpax.Results/Dpax.Results.csproj src/Dpax.Results/
RUN dotnet restore src/Dpax/Dpax.csproj
COPY src/ src/
RUN dotnet publish src/Dpax/Dpax.csproj --configuration Release --no-restore --output /out

FROM node:24-bookworm-slim AS frontend-build
WORKDIR /src
COPY frontend/dpax-frontend/package.json frontend/dpax-frontend/package-lock.json ./
RUN npm ci
COPY frontend/dpax-frontend/ ./
RUN npm run build

FROM caddy:2.11-alpine AS proxy

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS="" \
    ASPNETCORE_URLS=http://127.0.0.1:8081 \
    AdminBootstrap__GeneratePassword=true \
    ConnectionStrings__Dpax="Data Source=/data/dpax.db" \
    Storage__RootPath=/data/packages \
    HOME=/data \
    XDG_DATA_HOME=/data \
    XDG_CONFIG_HOME=/data/config

RUN mkdir -p /data/packages && chown -R "$APP_UID" /data
COPY --from=backend-build /out/ ./
COPY --from=frontend-build /src/dist/ /srv/frontend/
COPY --from=proxy /usr/bin/caddy /usr/local/bin/caddy
COPY docker/Caddyfile /etc/caddy/Caddyfile
COPY --chmod=755 docker/start.sh /usr/local/bin/dpax-start

USER $APP_UID
EXPOSE 8080
VOLUME ["/data"]
ENTRYPOINT ["/usr/local/bin/dpax-start"]
