# Image de l'API Reporting : compilation avec le SDK .NET, exécution avec le runtime ASP.NET.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restauration des paquets d'abord : couche réutilisée tant que le projet ne change pas
COPY Directory.Build.props .editorconfig ./
COPY src/GoodFood.Reporting.Api/GoodFood.Reporting.Api.csproj src/GoodFood.Reporting.Api/
RUN dotnet restore src/GoodFood.Reporting.Api/GoodFood.Reporting.Api.csproj

COPY src/ src/
RUN dotnet publish src/GoodFood.Reporting.Api/GoodFood.Reporting.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# Utilisateur non root fourni par l'image officielle
USER app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "GoodFood.Reporting.Api.dll"]
