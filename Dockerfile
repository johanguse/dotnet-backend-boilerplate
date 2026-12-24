FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0 AS restore
ARG TARGETARCH
WORKDIR /src

# Restore as a separate layer so source edits reuse cached NuGet packages.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/Modules/Directory.Build.props src/Modules/
COPY src/Boilerplate.Api/Boilerplate.Api.csproj src/Boilerplate.Api/
COPY src/Boilerplate.BuildingBlocks/Boilerplate.BuildingBlocks.csproj src/Boilerplate.BuildingBlocks/
COPY src/Modules/Boilerplate.Modules.Users/Boilerplate.Modules.Users.csproj src/Modules/Boilerplate.Modules.Users/
COPY src/Modules/Boilerplate.Modules.Organizations/Boilerplate.Modules.Organizations.csproj src/Modules/Boilerplate.Modules.Organizations/
COPY src/Modules/Boilerplate.Modules.Billing/Boilerplate.Modules.Billing.csproj src/Modules/Boilerplate.Modules.Billing/
COPY src/Modules/Boilerplate.Modules.Fiscal/Boilerplate.Modules.Fiscal.csproj src/Modules/Boilerplate.Modules.Fiscal/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet restore src/Boilerplate.Api/Boilerplate.Api.csproj -a $TARGETARCH

# Local dev hot-reload stage: docker build --target dev . (used by compose.dev.yaml).
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS dev
WORKDIR /src
ENV ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_USE_POLLING_FILE_WATCHER=true \
    DOTNET_WATCH_RESTART_ON_RUDE_EDIT=true
COPY --from=restore /src/ ./
COPY src/ src/
RUN dotnet restore src/Boilerplate.Api/Boilerplate.Api.csproj
EXPOSE 8080
ENTRYPOINT ["dotnet", "watch", "run", "--no-launch-profile", "--project", "src/Boilerplate.Api"]

FROM restore AS build
ARG TARGETARCH
COPY src/ src/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish src/Boilerplate.Api/Boilerplate.Api.csproj \
      -c Release \
      -a $TARGETARCH \
      --no-restore \
      -p:UseAppHost=false \
      -o /app

# Production & Staging immutable runtime image (build once, deploy anywhere).
# chiseled-extra keeps ICU + tzdata for PostgreSQL/globalization while stripping shell & apt.
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Boilerplate.Api.dll"]
