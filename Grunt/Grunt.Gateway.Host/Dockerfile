# Halo gateway host. Build from the repository root:
#   docker build -f Grunt/Grunt.Gateway.Host/Dockerfile -t halo-gateway .
# The 11.0 SDK builds the source generator (netstandard2.0) and the app, which targets net11.0 and runs on the
# chiseled (distroless, non-root) ASP.NET 11 runtime. Runs with a read-only root filesystem: tokens live on /data
# (mount a volume), nothing else is written.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY global.json ./
COPY Grunt/ Grunt/
COPY media/ media/
COPY README.md LICENSE ./
RUN dotnet restore Grunt/Grunt.Gateway.Host/Surprenant.Grunt.Gateway.Host.csproj -a $TARGETARCH
RUN dotnet publish Grunt/Grunt.Gateway.Host/Surprenant.Grunt.Gateway.Host.csproj -c Release -a $TARGETARCH --no-restore \
    -o /app /p:UseAppHost=false
# /data must exist in the image owned by the app user, so a fresh (anonymous or named) volume mounted there is writable.
RUN mkdir -p /data-owned

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled AS final
WORKDIR /app
COPY --from=build /app .
COPY --from=build --chown=1654:1654 /data-owned /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0 \
    Gateway__Auth__TokenPath=/data/tokens.json
VOLUME /data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Surprenant.Grunt.Gateway.Host.dll"]
