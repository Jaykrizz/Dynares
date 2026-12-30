# Security review

## Access control

- Every controller endpoint requires a signed-in user. Only `api/auth` and `api/system/status` are anonymous, and a test fails if another endpoint becomes anonymous.
- Every resume query is filtered by the signed-in user's id. Another user's resume returns 404.
- Access tokens are checked against the user's current security stamp, so deleting an account or resetting a password ends existing sessions.

## Email verification

`Auth__RequireEmailVerification` is `false` by default, as a temporary choice so sign-up works without email. Set it to `true`, with SMTP configured, to require verification. While it is `false`:

- Anyone can sign up with an address they do not own.
- Sign-up says when an email is already used, so it reveals which addresses have accounts. The `RateLimits:Email` limit slows down guessing.
- Accounts stay marked as unverified. Turning the setting on ends their sessions and asks them to verify.
- The API can start without SMTP. Password reset then returns 503 for every address, before looking up the account. If a configured mail server fails, the response is the same as for an unknown address.

## Token storage

- The access token (15 minutes) lives only in the Angular app's memory.
- The refresh token (14 days) is an `HttpOnly`, `SameSite=Strict` cookie scoped to `/api/auth`, marked `Secure` outside development. Only its hash is stored in the database.
- Refresh tokens rotate on each use. Reusing an old one ends that sign-in.
- `localStorage` holds only a flag that a session may exist, unsaved resume drafts, and AI keys the user chose to keep.

## CSRF

- API calls use a bearer token in the `Authorization` header, which browsers do not attach automatically.
- The cookie-based endpoints (`login`, `refresh`, `logout`, and `register` when it signs the user in) require the `X-DynaRes-Client: web` header. A cross-site page cannot send it without passing a CORS preflight.
- The refresh cookie is `SameSite=Strict`. If the API and app are ever hosted on different sites, keep them under one registrable domain so this setting can stay.

## CORS

- Only origins listed in `Cors:AllowedOrigins` are allowed. Wildcards and entries with paths stop the API at startup.
- Allowed methods and headers are limited to those the app uses.

## XSS

- Angular escapes all interpolated text. `frontend/scripts/check-security.mjs` fails CI if code uses `innerHTML`, `bypassSecurityTrust*`, or similar APIs.
- Production and staging builds include a Content Security Policy that allows only the app's own scripts and limits network calls to the API and the three AI providers. If the API is served from another origin, pass that origin to `frontend/scripts/add-csp.mjs`.
- Resume links must be `http` or `https`.
- API responses send `Content-Security-Policy: default-src 'none'`, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, and `Referrer-Policy: no-referrer`.
- When hosting the frontend, also send `frame-ancestors 'none'` as a response header, because a meta tag cannot set it.

## Input validation

- Request bodies are limited to 1 MB, and to 16 KB for auth and account endpoints.
- Account and resume input is validated on the server, including lengths, list sizes, dates, links, and control characters.

## Rate limits

| Limit | Default | Applies to |
| --- | --- | --- |
| `RateLimits:Global` | 300 per minute | Each user or address |
| `RateLimits:Auth` | 20 per minute | Login, verify email, reset password |
| `RateLimits:Email` | 10 per 15 minutes | Register, resend verification, forgot password |
| `RateLimits:Export` | 30 per minute | File downloads |
| `RateLimits:Sensitive` | 10 per 15 minutes | Account and data deletion |

Five wrong passwords lock an account for 15 minutes. Limits are kept in memory per API instance. Behind a reverse proxy, list its addresses in `Proxy:KnownProxies` so limits apply to the real client.

## Errors and logs

- Unexpected errors return a generic message and a `traceId`.
- Outside development, logs are JSON. Each request logs its method, route template, status, duration, and user id. Query strings, headers, and bodies are not logged.

## Dependency and security checks

CI runs `dotnet list package --vulnerable --include-transitive`, `npm audit --audit-level=high`, the frontend DOM check, and `scripts/check-secrets.sh`. The backend build treats NuGet audit and security analyzer warnings as errors.
