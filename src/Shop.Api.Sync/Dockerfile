# Build context: src/ (the API project references sibling projects).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first, so the restore layer is reused until dependencies change.
COPY Shop.Domain/Shop.Domain.csproj Shop.Domain/
COPY Shop.Application/Shop.Application.csproj Shop.Application/
COPY Shop.Infrastructure/Shop.Infrastructure.csproj Shop.Infrastructure/
COPY Shop.Api.Common/Shop.Api.Common.csproj Shop.Api.Common/
COPY Shop.Api.Sync/Shop.Api.Sync.csproj Shop.Api.Sync/
RUN dotnet restore Shop.Api.Sync/Shop.Api.Sync.csproj

COPY . .
RUN dotnet publish Shop.Api.Sync/Shop.Api.Sync.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Non-root user shipped with the .NET images; the app listens on 8080 by default.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Shop.Api.Sync.dll"]