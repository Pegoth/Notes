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
ARG NUGET_PASS
WORKDIR /src
COPY ["Notes.API/Notes.API.csproj", "Notes.API/"]
COPY ["Notes.Persistence/Notes.Persistence.csproj", "Notes.Persistence/"]
RUN dotnet nuget add source -u $NUGET_USER -p $NUGET_PASS --store-password-in-clear-text "https://nuget.pkg.github.com/Pegoth/index.json"
RUN dotnet restore "./Notes.API/Notes.API.csproj"
COPY . .
WORKDIR "/src/Notes.API"
RUN dotnet build "./Notes.API.csproj" --no-restore -c $BUILD_CONFIGURATION -o /app/build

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
RUN dotnet publish "./Notes.API.csproj" --no-restore -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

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