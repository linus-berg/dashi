# syntax=docker/dockerfile:1
# Dashi in one image: the web UI is built and tested in a Node stage, the
# API in a .NET stage, and the runtime serves both from one process.
#
#   docker build -t dashi .                                # tests run during the build
#   docker build --build-arg SKIP_TESTS=true -t dashi .    # without them
#   docker buildx build --platform linux/amd64,linux/arm64 .
#
# Both build stages run on the build machine's platform (cross-compiling for
# the target), so no emulation is needed.

FROM --platform=$BUILDPLATFORM node:26-alpine AS web
ARG SKIP_TESTS=false
RUN npm install --global yarn@1.22.22
WORKDIR /src/dashi-web
COPY dashi-web/package.json dashi-web/yarn.lock ./
RUN yarn install --frozen-lockfile --non-interactive --network-timeout 600000
COPY dashi-web/ ./
# A unit test checks this list against the installed @blueprintjs/icons.
COPY Dashi.Api/Catalog/BlueprintIcons.txt /src/Dashi.Api/Catalog/
RUN if [ "$SKIP_TESTS" != "true" ]; then yarn lint && yarn test; fi
RUN yarn build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
ARG BUILD_CONFIGURATION=Release
ARG SKIP_TESTS=false
# Set by the release workflow from the release tag (v1.2.3 -> 1.2.3).
ARG VERSION=0.0.0-dev
WORKDIR /src

COPY ["Dashi.sln", "./"]
COPY ["Dashi.Api/Dashi.Api.csproj", "Dashi.Api/"]
COPY ["Dashi.Tests/Dashi.Tests.csproj", "Dashi.Tests/"]
RUN dotnet restore "Dashi.Tests/Dashi.Tests.csproj"

COPY . .
# The tests need nothing but the source tree (they make their own
# certificates and serve a fake UI build).
RUN if [ "$SKIP_TESTS" != "true" ]; then \
      dotnet test "Dashi.Tests/Dashi.Tests.csproj" \
        -c $BUILD_CONFIGURATION --no-restore; \
    fi
RUN dotnet publish "Dashi.Api/Dashi.Api.csproj" -a $TARGETARCH \
      -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false \
      /p:Version=$VERSION

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
# Dashi's health checks verify TLS against the OS trust store. To bake an
# internal CA into the image, put it next to this Dockerfile and uncomment:
#   USER root
#   COPY internal-ca.crt /usr/local/share/ca-certificates/internal-ca.crt
#   RUN update-ca-certificates
# Or, without rebuilding, mount it into a directory and add that directory
# with SSL_CERT_DIR=/etc/ssl/certs:/etc/dashi/ca (see deploy/docker-compose.yml).
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    DASHI_CONFIG=/etc/dashi/dashi.yaml
EXPOSE 8080 8443
USER $APP_UID
COPY --from=build /app/publish .
COPY --from=web /src/dashi-web/dist ./wwwroot
ENTRYPOINT ["dotnet", "Dashi.Api.dll"]
