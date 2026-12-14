# Builds the web app.
FROM --platform=$BUILDPLATFORM node:24-slim AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

# Publishes the API for the image's platform, so only that platform's native libraries are included.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS api
ARG TARGETARCH
WORKDIR /src
COPY api/FinHub.Api/FinHub.Api.csproj api/FinHub.Api/
RUN dotnet restore api/FinHub.Api --arch $TARGETARCH
COPY api/FinHub.Api/ api/FinHub.Api/
RUN dotnet publish api/FinHub.Api --arch $TARGETARCH --no-restore --configuration Release --output /app

# Runs the API, which serves the web app from the wwwroot folder beside it.
# The base has no shell and no package manager; "extra" adds the culture and time zone data the API needs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=api /app ./
COPY --from=web /src/web/dist ./wwwroot
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "FinHub.Api.dll"]
