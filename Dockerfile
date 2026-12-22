# Tarol Workbook: Workbook.Host with the built app in wwwroot and the example checklists as seed.
#
#   docker build --secret id=packages_token,env=NODE_AUTH_TOKEN -t tarol-workbook .
#   docker compose -f deploy/workbook/compose.yml up        # with PostgreSQL
#
# packages_token reads the @clorat npm packages and the Tarol NuGet packages from GitHub Packages (scope read:packages); it is
# a build secret, never a layer. The data is kept in PostgreSQL when ConnectionStrings__Workbook is set, else in memory (every
# start begins with the seed again). The seed goes into an empty store only. Production (the default environment) signs
# nobody in and refuses every call; Staging signs every request in as Workbook:TestUser and belongs only behind a proxy that
# asks for a password. Taken over from Tarol Atlas.

# --- web app -----------------------------------------------------------------------------------------------------------
FROM ghcr.io/clorat/mirror/node:22-bookworm-slim AS ui
WORKDIR /src/ui
RUN corepack enable
COPY ui/package.json ui/pnpm-lock.yaml ui/pnpm-workspace.yaml ui/.npmrc ./
RUN --mount=type=secret,id=packages_token,env=NODE_AUTH_TOKEN pnpm install --frozen-lockfile
COPY ui/ ./
RUN pnpm build

# --- host --------------------------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS host
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props ./
COPY net/Workbook/Workbook.csproj net/Workbook/
COPY net/Workbook.Host/Workbook.Host.csproj net/Workbook.Host/
# NuGet reads a source's credentials from NuGetPackageSourceCredentials_<source>; the token exists only during this RUN
RUN --mount=type=secret,id=packages_token,env=PACKAGES_TOKEN \
    NuGetPackageSourceCredentials_github="Username=docker;Password=$PACKAGES_TOKEN" dotnet restore net/Workbook.Host
COPY net/Workbook/ net/Workbook/
# the language's description is built into the domain assembly (ChecklistLanguage)
COPY docs/checklist-language.md docs/
COPY net/Workbook.Host/ net/Workbook.Host/
RUN dotnet publish net/Workbook.Host -c Release -o /app --no-restore --nologo

# --- runtime -----------------------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
# links the GHCR package to the repository (its permissions and page)
LABEL org.opencontainers.image.source=https://github.com/CLorat/Tarol-Workbook \
      org.opencontainers.image.description="Tarol Workbook"
COPY --from=host /app /app
COPY --from=ui /src/ui/dist /app/wwwroot
COPY seed/checklists.json /app/seed/checklists.json
USER app
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Workbook__Seed=/app/seed/checklists.json \
    Workbook__TimeZone=Europe/Berlin \
    DOTNET_NOLOGO=1
EXPOSE 8080
# /api/me answers once the seed is in and somebody is signed in (Staging, Development); in Production it is 401, unhealthy.
# bash's /dev/tcp: no curl or wget needed in the image
HEALTHCHECK --interval=30s --timeout=3s --start-period=30s \
  CMD ["/bin/bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/${ASPNETCORE_HTTP_PORTS%%[;,]*} && printf 'GET /api/me HTTP/1.0\\r\\n\\r\\n' >&3 && grep -q ' 200 ' <&3"]
ENTRYPOINT ["/app/Workbook.Host"]
