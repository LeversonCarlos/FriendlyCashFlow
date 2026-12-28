# syntax=docker/dockerfile:1

# The whole application in one image: the API with the compiled frontend inside (wwwroot).
# It listens on 8080 and needs a SQL Server, named in ConnectionStrings__Default.
# docker-compose.yml, beside this file, brings one along; .docs/installation.md has the settings.
#
# The files it copies are those of the whole repository, so it is built from the root:
#   docker build -f .docker/Dockerfile -t friendly-cash-flow .

FROM node:22-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src/backend
# The project files go first: the packages are restored once and reused while only the code changes.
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

# What the installation makes for itself lives in /data: the key that signs the sessions and protects
# what is stored encrypted. Mount a volume there, or the key changes every time the container is made.
RUN mkdir /data && chown $APP_UID /data
VOLUME /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Auth__JwtSecretFile=/data/session.key

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "CashFlow.Api.dll"]
