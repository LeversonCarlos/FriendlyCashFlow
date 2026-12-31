# syntax=docker/dockerfile:1

# Build from the root of the repository: docker build -f .docker/Dockerfile .

FROM node:22-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src/backend
COPY backend/global.json backend/nuget.config backend/Directory.Build.props backend/Directory.Packages.props ./
COPY backend/src/CashFlow.Domain/CashFlow.Domain.csproj src/CashFlow.Domain/
COPY backend/src/CashFlow.Application/CashFlow.Application.csproj src/CashFlow.Application/
COPY backend/src/CashFlow.Infrastructure/CashFlow.Infrastructure.csproj src/CashFlow.Infrastructure/
COPY backend/src/CashFlow.Api/CashFlow.Api.csproj src/CashFlow.Api/
RUN dotnet restore src/CashFlow.Api
COPY backend/src/ src/
ARG VERSION=7.0.0
RUN dotnet publish src/CashFlow.Api --configuration Release --no-restore --output /app -p:Version=$VERSION

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=backend /app ./
COPY --from=frontend /src/frontend/dist/friendly-cash-flow/browser ./wwwroot

# /data holds the generated key. Without a volume it changes with every new container.
RUN mkdir /data && chown $APP_UID /data
VOLUME /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Auth__JwtSecretFile=/data/session.key

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "CashFlow.Api.dll"]
