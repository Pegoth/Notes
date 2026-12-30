# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
ARG NUGET_USER
# The feed of the LogWrapper packages. Gitea builds with its own.
ARG NUGET_SOURCE=https://nuget.pkg.github.com/Pegoth/index.json
WORKDIR /src
COPY ["Notes.API/Notes.API.csproj", "Notes.API/"]
COPY ["Notes.Persistence/Notes.Persistence.csproj", "Notes.Persistence/"]
# The token comes as a build secret, and the source that holds it is removed in the same step, so no layer keeps it
RUN --mount=type=secret,id=nuget_pass,required=true \
    dotnet nuget add source -n Pegoth -u "$NUGET_USER" -p "$(cat /run/secrets/nuget_pass)" --store-password-in-clear-text "$NUGET_SOURCE" \
 && dotnet restore "./Notes.API/Notes.API.csproj" \
 && dotnet nuget remove source Pegoth
COPY . .
WORKDIR "/src/Notes.API"
# Without -o, so that publish finds what was built
RUN dotnet build "./Notes.API.csproj" --no-restore -c $BUILD_CONFIGURATION

# This stage is used to build the client project
FROM oven/bun:1 AS client-build
WORKDIR /src
COPY ["Notes.Client/package.json", "Notes.Client/"]
COPY ["Notes.Client/bun.lock", "Notes.Client/"]
WORKDIR "/src/Notes.Client"
RUN bun install --frozen-lockfile
WORKDIR /src
COPY ["Notes.Client", "Notes.Client"]
WORKDIR "/src/Notes.Client"
RUN bun build-only

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Notes.API.csproj" --no-build -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
COPY --from=client-build /src/Notes.Client/dist ./wwwroot

# The SQLite database lives in a volume, writable by the app user
USER root
RUN mkdir -p /data && chown $APP_UID /data
USER $APP_UID
ENV Database=/data/notes.db
VOLUME /data

ENTRYPOINT ["dotnet", "Notes.API.dll"]