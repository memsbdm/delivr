FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

ARG BUILD_CONFIGURATION=Release

WORKDIR /source

COPY Directory.build.props ./
COPY Delivr.Api/Delivr.Api.csproj Delivr.Api/
COPY Delivr.Application/Delivr.Application.csproj Delivr.Application/
COPY Delivr.Domain/Delivr.Domain.csproj Delivr.Domain/
COPY Delivr.Infrastructure/Delivr.Infrastructure.csproj Delivr.Infrastructure/

RUN dotnet restore Delivr.Api/Delivr.Api.csproj

COPY Delivr.Api/ Delivr.Api/
COPY Delivr.Application/ Delivr.Application/
COPY Delivr.Domain/ Delivr.Domain/
COPY Delivr.Infrastructure/ Delivr.Infrastructure/

RUN dotnet publish Delivr.Api/Delivr.Api.csproj \
    --configuration $BUILD_CONFIGURATION \
    --output /app/publish \
    --no-restore \
    /p:OpenApiGenerateDocumentsOnBuild=false \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

ENV ASPNETCORE_HTTP_PORTS=8080

EXPOSE 8080

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish ./

USER $APP_UID

ENTRYPOINT ["dotnet", "Delivr.Api.dll"]
