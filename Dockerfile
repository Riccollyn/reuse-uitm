FROM caddy:2 AS web
COPY deploy/Caddyfile /etc/caddy/Caddyfile

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build-api
WORKDIR /src
COPY NuGet.Config ./
COPY backend/ ./backend/
RUN dotnet publish backend/ReUseUiTM.Api/ReUseUiTM.Api.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build-api /out ./
COPY frontend/public/assets/ ./wwwroot/assets/
RUN mkdir -p /app/listing-photos /app/session-keys && chown -R app:app /app/listing-photos /app/session-keys
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
ENTRYPOINT ["dotnet", "ReUseUiTM.Api.dll"]
