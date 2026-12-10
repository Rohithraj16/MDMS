FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY backend/MDMS.Domain/MDMS.Domain.csproj backend/MDMS.Domain/
COPY backend/MDMS.Application/MDMS.Application.csproj backend/MDMS.Application/
COPY backend/MDMS.Infrastructure/MDMS.Infrastructure.csproj backend/MDMS.Infrastructure/
COPY backend/MDMS.API/MDMS.API.csproj backend/MDMS.API/
RUN dotnet restore backend/MDMS.API/MDMS.API.csproj

COPY backend/ backend/
RUN dotnet publish backend/MDMS.API/MDMS.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=
EXPOSE 10000

ENTRYPOINT ["sh", "-c", "exec dotnet MDMS.API.dll --urls http://0.0.0.0:${PORT:-10000}"]
