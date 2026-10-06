FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SurvivorJourney.Backend.csproj ./
RUN dotnet restore SurvivorJourney.Backend.csproj

COPY . ./
RUN dotnet publish SurvivorJourney.Backend.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app/publish ./

EXPOSE 8080
USER $APP_UID

ENTRYPOINT ["dotnet", "SurvivorJourney.Backend.dll"]
