# PlanMi API — herhangi bir Docker ortamında çalışır (Azure App Service, AWS, Hetzner...)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /src
COPY Directory.Build.props PlanMi.slnx ./
COPY src/ src/
RUN dotnet restore src/PlanMi.Api/PlanMi.Api.csproj
RUN dotnet publish src/PlanMi.Api/PlanMi.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "PlanMi.Api.dll"]
