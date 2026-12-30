# DynaRes

DynaRes is a resume builder with an ASP.NET Core API, an Angular app, and a MySQL database.

## Layout

```
backend/
  DynaRes.slnx
  src/
    DynaRes.Api             HTTP endpoints, auth setup, health checks, API docs
    DynaRes.Application     Use cases and the interfaces infrastructure implements
    DynaRes.Domain          Core entities and rules
    DynaRes.Infrastructure  EF Core, MySQL, Identity, email, and migrations
  tests/
    DynaRes.Api.Tests       API and authentication tests
frontend/
  src/app/core              App-wide services
  src/app/features          Feature areas (standalone components)
  src/environments          Development, staging, and production settings
shared/templates            Template definitions used by the preview and exports
shared/fonts                Resume fonts used by the preview, PDF, and DOCX
docs/                       Security, privacy, and recovery procedures
scripts/                    Database backup, restore, and secret checks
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
| `/api/auth/*` | Sign up, verify email, log in, refresh, log out, reset password |
| `/api/auth/settings` | Whether email verification is required and password reset is available |
| `/api/account` | Profile and account deletion (signed in) |
| `/api/resumes` | Create, list, read, update, rename, duplicate, and delete resumes (signed in) |
| `/swagger` | Swagger UI |
| `/openapi/v1.json` | OpenAPI document |

### 4. Start the Angular app

```sh
cd frontend
npm ci
npm start
```

Open http://localhost:4200. The dev server forwards `/api` and `/health` to the API.

## Accounts

Users sign up and go straight to their dashboard. Email verification is temporarily off; see [Email verification](#email-verification). Every controller endpoint needs a signed-in user unless it is marked `[AllowAnonymous]`.

- The access token lasts 15 minutes and is kept only in browser memory.
- The refresh token is an HttpOnly cookie scoped to `/api/auth`. Only its hash is stored, and each use replaces it. Reusing an old one ends that session.
- Cookie-based endpoints require the `X-DynaRes-Client: web` header.
- In development, emails are saved as text files in `backend/src/DynaRes.Api/.mail`. Open the newest file to find the verification or reset link.
- Development makes a temporary signing key when `Auth:SigningKey` is empty.

### Email verification

`Auth__RequireEmailVerification` controls whether new users must verify their email. It is `false` by default in every environment. The web app reads it from the API, so changing it needs only an API restart.

| | `false` (default) | `true` |
| --- | --- | --- |
| Sign up | Signs the user in; no email is sent | Sends a verification link; the user logs in after opening it |
| Email already used | Shows a message saying so | Looks the same as a new sign-up and emails the owner |
| Unverified accounts | Can log in with their password | Must verify first |
| SMTP outside development | Optional | Required, or the API does not start |

Accounts made while it is `false` stay unverified. Turning it to `true` signs them out and asks them to verify.

Password reset always needs email. If SMTP is not set up, "Forgot password" says that reset is unavailable, gives the same answer for every address, and changes nothing. A user who forgets their password cannot get back in until email is set up.

## Resumes

Each resume belongs to one user. Its sections and entries are stored as a versioned JSON document in MySQL.

| Request | Purpose |
| --- | --- |
| `GET /api/resumes?page=1&pageSize=20&search=` | List your resumes, newest first |
| `POST /api/resumes` | Create a resume; only `title` is required |
| `GET /api/resumes/{id}` | Read a resume |
| `PUT /api/resumes/{id}` | Replace title, template, and content |
| `PATCH /api/resumes/{id}/title` | Rename |
| `POST /api/resumes/{id}/duplicate` | Copy |
| `DELETE /api/resumes/{id}?version=` | Delete |
| `GET /api/resumes/{id}/export/{pdf\|docx}` | Download the saved resume |

Update, rename, and delete need the `version` you last read. A stale version returns `409 Conflict`. Another user's resume returns `404 Not Found`.

In the web app, `/dashboard` lists resumes and `/resumes/{id}` opens the editor. The editor saves automatically. If a save fails, the unsaved changes are kept in this browser's local storage and offered for recovery next time.

## Templates

`shared/templates/templates.json` defines the Classic, Modern, and Compact templates and the safe range for each style setting. The API serves them at `GET /api/templates` and rejects styles outside those ranges.

Every template offers all 14 fonts at sizes from 8 to 16 pt. The font controls sit above the live preview and at the top of the Design panel.

A resume is turned into an ordered list of layout blocks before it is drawn. The backend (`ResumeDocumentBuilder`) and the preview (`buildDocument`) produce the same blocks, and both are tested against `shared/templates/fixtures`.

## Exports

The editor's Download PDF and Download DOCX buttons save pending changes, then download the file. Downloads are unlimited.

- DOCX files are built with the Open XML SDK (`DocumentFormat.OpenXml`, MIT).
- PDF files are drawn with SkiaSharp (MIT).
- The preview and PDFs use the bundled fonts in `shared/fonts`, licensed under the SIL Open Font License 1.1. DOCX files embed the same fonts, except for Arial, Times New Roman, and Courier New, which most computers already have.

## AI help

Users add their own Gemini, OpenAI, or Groq key in Settings. The browser calls the provider directly, and keys are never sent to the DynaRes API. Keys stay in session storage by default; keeping them on the device requires confirming a warning.

| Provider | Default model | Browser calls |
| --- | --- | --- |
| Gemini | `gemini-helium` | Allowed by CORS |
| OpenAI | `gpt-6.2-sol` | Allowed by CORS |
| Groq | `openai/gpt-oss-120b` | Allowed by CORS |

Users can change the model in Settings. If a provider stops allowing browser calls, set `browserSupported` to `false` in `frontend/src/app/features/ai/providers.ts`; the app then explains that the provider is unavailable.

## Environments

| | Development | Staging | Production |
| --- | --- | --- | --- |
| API | `appsettings.Development.json` | `appsettings.Staging.json` | `appsettings.Production.json` |
| Angular | `npm run build:development` | `npm run build:staging` | `npm run build` |
| API docs | On | On | Off |
| Email | Saved to files | SMTP | SMTP |
| Refresh cookie | HttpOnly, SameSite=Strict | Also Secure | Also Secure |

Pick the API environment with `ASPNETCORE_ENVIRONMENT`. Outside development, supply settings as environment variables:

- `ConnectionStrings__Default` (required)
- `Auth__SigningKey` (required, at least 32 bytes)
- `Auth__FrontendBaseUrl` (required, used in email links)
- `Auth__RequireEmailVerification` (defaults to `false`; see [Email verification](#email-verification))
- `Email__Smtp__Host`, `Email__Smtp__UserName`, `Email__Smtp__Password`, and `Email__From` for sending email (required when `Auth__RequireEmailVerification` is `true`)
- `Auth__RefreshCookie__SameSite` and `Auth__RefreshCookie__Domain` if the web app and API are on different sites
- `Cors__AllowedOrigins__0` (the frontend origin, if it differs from the API origin)
- `Database__ServerVersion` (defaults to `8.0.36`)
- `Proxy__KnownProxies__0` (the reverse proxy's address, so rate limits see real clients)

Angular environment files are sent to the browser, so keep secrets out of them. They assume the API shares the frontend's origin; set `apiBaseUrl` if it does not, and pass that origin to `scripts/add-csp.mjs`.

## Security, privacy, and recovery

- [Security review](docs/security.md)
- [Privacy procedures](docs/privacy.md)
- [Backup and recovery](docs/backup-and-recovery.md)

## Tests

```sh
cd backend && dotnet test
cd frontend && npx ng test --watch=false
```

The API tests use an in-memory SQLite database. To run them on MySQL, set `DYNARES_TEST_MYSQL` to a connection string for a throwaway database; the tests recreate it.

CI runs both, plus dependency and security checks, on pull requests and on pushes to `main`.
