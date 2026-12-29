# DynaRes

DynaRes is a resume builder. This repository holds the project foundation: an ASP.NET Core API, an Angular app, and a MySQL database.

## Layout

```
backend/
  DynaRes.slnx
  src/
    DynaRes.Api             HTTP endpoints, health checks, API docs, configuration
    DynaRes.Application     Use cases and the interfaces infrastructure implements
    DynaRes.Domain          Core entities and rules
    DynaRes.Infrastructure  EF Core, MySQL, and migrations
  tests/
    DynaRes.Api.Tests       API smoke tests
frontend/
  src/app/core              App-wide services
  src/app/features          Feature areas (standalone components)
  src/environments          Development, staging, and production settings
docker-compose.yml          Local MySQL
origin.ci.ts                CI build
```

## Prerequisites

- .NET 10 SDK
- Node.js 22.22.3+ or 24.15.0+
- MySQL 8, either through Docker Compose or a local install

## Run locally

### 1. Start MySQL

```sh
cp .env.example .env   # then fill in your own passwords
docker compose up -d
```

### 2. Store the connection string

The connection string is never committed. Save it in .NET user secrets:

```sh
cd backend
dotnet user-secrets set "ConnectionStrings:Default" \
  "Server=localhost;Port=3306;Database=dynares;User=dynares;Password=<your password>" \
  --project src/DynaRes.Api
```

### 3. Apply migrations and start the API

```sh
dotnet tool restore
dotnet ef database update --project src/DynaRes.Infrastructure --startup-project src/DynaRes.Api
dotnet run --project src/DynaRes.Api --launch-profile http
```

The API listens on http://localhost:5080.

| Path | Purpose |
| --- | --- |
| `/health` | Overall health, including the database |
| `/health/live` | The API process is running |
| `/health/ready` | The API can reach MySQL |
| `/api/system/status` | Environment and database migration status |
| `/swagger` | Swagger UI |
| `/openapi/v1.json` | OpenAPI document |

### 4. Start the Angular app

```sh
cd frontend
npm ci
npm start
```

Open http://localhost:4200. The dev server forwards `/api` and `/health` to the API.

## Environments

| | Development | Staging | Production |
| --- | --- | --- | --- |
| API | `appsettings.Development.json` | `appsettings.Staging.json` | `appsettings.Production.json` |
| Angular | `npm run build:development` | `npm run build:staging` | `npm run build` |
| API docs | On | On | Off |

Pick the API environment with `ASPNETCORE_ENVIRONMENT`. Outside development, supply settings as environment variables:

- `ConnectionStrings__Default` (required)
- `Cors__AllowedOrigins__0` (the frontend origin, if it differs from the API origin)
- `Database__ServerVersion` (defaults to `8.0.36`)

Angular environment files are sent to the browser, so keep secrets out of them. They assume the API shares the frontend's origin; set `apiBaseUrl` if it does not.

## Tests

```sh
cd backend && dotnet test
cd frontend && npx ng test --watch=false
```

CI runs both on pull requests and on pushes to `main`.
