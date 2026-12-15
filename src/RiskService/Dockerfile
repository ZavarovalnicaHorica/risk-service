FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/RiskService/RiskService.csproj src/RiskService/
COPY contracts/risk-assessment.proto contracts/
RUN dotnet restore src/RiskService/RiskService.csproj

COPY src/RiskService/ src/RiskService/
COPY contracts/ contracts/
RUN dotnet publish src/RiskService/RiskService.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=https://+:7262
EXPOSE 7262

USER app
ENTRYPOINT ["dotnet", "RiskService.dll"]
