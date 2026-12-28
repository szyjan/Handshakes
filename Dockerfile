# Packs Handshakes with everything it needs to run. Start it with container.cmd, see "Container" in docs/overview.md.
# The versions below follow a major version, so that "container.cmd update" brings their security updates.

FROM node:24-slim AS page
WORKDIR /build/web
# Packages are downloaded again only when the list of packages has changed.
COPY web/package.json web/package-lock.json web/.npmrc ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS server
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
WORKDIR /build
COPY global.json Directory.Build.props .editorconfig ./
COPY src/Handshakes.Api/Handshakes.Api.csproj src/Handshakes.Api/
RUN dotnet restore src/Handshakes.Api
COPY src/ src/
COPY --from=page /build/src/Handshakes.Api/wwwroot/ src/Handshakes.Api/wwwroot/
# The API description is only needed for generating the types of the frontend, which are in the repository.
RUN dotnet publish src/Handshakes.Api --no-restore --output /out -p:OpenApiGenerateDocuments=false && mkdir /empty

# "Chiseled" has no shell or package manager, and does not run as administrator. "Extra" adds languages and time zones.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
# container.cmd removes older images that have this label.
LABEL app=handshakes
WORKDIR /app
COPY --from=server /out ./
# A new volume takes over the owner of this folder.
COPY --from=server --chown=$APP_UID:$APP_UID /empty/ /data/
# "Urls" replaces the address in appsettings.json. ASPNETCORE_URLS would not. The port that the image sets is not used.
# Everything else is read-only, so temporary files also go to the data folder.
ENV Urls=http://+:8080 \
    ASPNETCORE_HTTP_PORTS= \
    Handshakes__DataFolder=/data \
    SQLITE_TMPDIR=/data \
    TMPDIR=/data \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "Handshakes.Api.dll"]
