FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props ./
COPY src/Zbir.Domain/Zbir.Domain.csproj src/Zbir.Domain/
COPY src/Zbir.Infrastructure/Zbir.Infrastructure.csproj src/Zbir.Infrastructure/
COPY src/Zbir.Api/Zbir.Api.csproj src/Zbir.Api/
COPY src/Zbir.Worker/Zbir.Worker.csproj src/Zbir.Worker/
ENV PublishReadyToRun=true UseCurrentRuntimeIdentifier=true SelfContained=false
RUN dotnet restore src/Zbir.Api && dotnet restore src/Zbir.Worker
COPY src src
RUN dotnet publish src/Zbir.Api --no-restore -c Release -o /out/api \
    && dotnet publish src/Zbir.Worker --no-restore -c Release -o /out/worker

FROM node:24-alpine AS web
WORKDIR /source
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web .
RUN npm run build -- --output-path=/out/web

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS worker
WORKDIR /app
COPY --from=build /out/worker .
USER $APP_UID
ENTRYPOINT ["dotnet", "Zbir.Worker.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /out/api .
COPY --from=web /out/web/browser wwwroot
USER $APP_UID
ENTRYPOINT ["dotnet", "Zbir.Api.dll"]
