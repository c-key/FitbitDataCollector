FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src ./src
RUN dotnet publish src/Web --configuration Release --output /app -p:RestoreLockedMode=true
RUN mkdir -p /volumes/data /volumes/keys

# „extra“ enthält die Zeitzonen. Das Image hat keine Shell und läuft ohne root.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
WORKDIR /app
COPY --from=build /app .
# Neue Volumes übernehmen Besitzer und Rechte von hier.
COPY --from=build --chown=$APP_UID:$APP_UID --chmod=700 /volumes/data /data
COPY --from=build --chown=$APP_UID:$APP_UID --chmod=700 /volumes/keys /keys
ENV Urls=http://+:5080 \
    ASPNETCORE_HTTP_PORTS= \
    Collector__DataDirectory=/data \
    Collector__KeysDirectory=/keys
EXPOSE 5080
USER $APP_UID
ENTRYPOINT ["dotnet", "HealthDataCollector.dll"]
