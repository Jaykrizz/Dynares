# Running with Docker

`docker-compose.prod.yml` runs the whole app in containers. The development `docker-compose.yml` is separate and unchanged.

| Service | Image | Role |
| --- | --- | --- |
| `ui` | `docker/ui/Dockerfile` | Unprivileged Nginx serving the Angular production build and proxying `/api` and `/health` |
| `backend` | `docker/backend/Dockerfile` | .NET 10 API running as a non-root user |
| `mysql` | `mysql:8.4` | Database on the `mysql-data` volume, with no published port |
| `migrate` | Same image as `backend` | One-shot job that applies EF Core migrations before the API starts |

Both images are built from the repository root so they include `shared/`.

## Configure

```sh
cp .env.prod.example .env.prod
chmod 600 .env.prod
```

Fill in `.env.prod`. It is ignored by Git and excluded from image builds. Every secret reaches the containers as an environment variable at runtime.

- `ConnectionStrings__Default` must point at host `mysql` and use the same database, user, and password as the `MYSQL_*` values. Prefer a password of letters and digits, because `;` and quotes need escaping in a connection string.
- `Auth__SigningKey` needs at least 32 random bytes. `openssl rand -base64 48` creates one.
- `Auth__FrontendBaseUrl` is the public `https://` address of the site.
- `Email__From` and `Email__Smtp__Host` are required. Set `Email__Smtp__UserName` and `Email__Smtp__Password` if your SMTP server needs them.

MySQL applies `MYSQL_*` only when it creates the volume. Changing those values later does not change the database users.

## Build and start

```sh
docker compose --env-file .env.prod -f docker-compose.prod.yml build
docker compose --env-file .env.prod -f docker-compose.prod.yml up -d --wait
```

Compose starts MySQL, waits for it to be healthy, applies migrations, starts the API, and then starts the UI. The UI listens on `http://127.0.0.1:8080`.

```sh
curl http://127.0.0.1:8080/health/ready
docker compose --env-file .env.prod -f docker-compose.prod.yml ps -a
docker compose --env-file .env.prod -f docker-compose.prod.yml logs -f backend
```

To build the images without Compose:

```sh
docker build -f docker/ui/Dockerfile -t dynares-ui .
docker build -f docker/backend/Dockerfile -t dynares-backend .
```

## Migrations

Each `up` runs the `migrate` service, which starts the API image with `--migrate`. It applies any pending EF Core migrations and exits, and it only receives the connection string. The API starts only after it succeeds. If it fails, read `docker compose --env-file .env.prod -f docker-compose.prod.yml logs migrate`.

To apply migrations on their own:

```sh
docker compose --env-file .env.prod -f docker-compose.prod.yml run --rm migrate
```

## Updating

Take a backup first, then rebuild and restart:

```sh
docker compose --env-file .env.prod -f docker-compose.prod.yml up -d --build --wait
```

Set `DYNARES_TAG` to tag the built images, for example with a Git commit, so you can roll back to an earlier image.

`down` stops the stack and keeps the database. `down -v` deletes the database volume.

## HTTPS

The UI container serves plain HTTP. Put an HTTPS reverse proxy or load balancer, such as Caddy, Nginx, or a cloud load balancer, in front of it in production. The refresh cookie is `Secure` outside development, so browsers only keep users signed in over HTTPS.

The UI is bound to `127.0.0.1` by default, which suits a proxy on the same host. Set `UI_BIND_ADDRESS` and `UI_PORT` if the proxy runs elsewhere, and firewall that port so only the proxy can reach it.

A Caddy example on the same host:

```
dynares.example.com {
    reverse_proxy 127.0.0.1:8080
}
```

## Client addresses and rate limits

The UI container has a fixed address on the internal `app` network, and the API trusts that address through `Proxy__KnownProxies__0`. Nginx replaces `X-Forwarded-For` with the address it saw, so rate limits apply to each client.

When an HTTPS proxy sits in front of the UI, set `TRUSTED_PROXY` to the address or CIDR that proxy connects from. Nginx then reads the client from that proxy's `X-Forwarded-For` and passes on its `X-Forwarded-Proto`. Other callers cannot set either header.

For a proxy on the same host, the connecting address is usually the `app` network gateway, `10.89.0.1`. Confirm it in `docker compose --env-file .env.prod -f docker-compose.prod.yml logs ui`, which logs the address of each request.

If `10.89.0.0/24` conflicts with another network, change `DYNARES_NET_PREFIX`.

## Security headers

Nginx sends `Content-Security-Policy: frame-ancestors 'none'`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Cross-Origin-Opener-Policy`, and `Permissions-Policy` with the app. The rest of the Content Security Policy stays in the meta tag that `frontend/scripts/add-csp.mjs` writes into `index.html`. Nginx also sends `Strict-Transport-Security` when a trusted proxy reports HTTPS. Proxied API responses keep the API's own headers.

## Hardening

- Every service runs as a non-root user with `no-new-privileges` and all Linux capabilities dropped.
- `ui`, `backend`, and `migrate` have read-only root filesystems with a temporary `/tmp`.
- MySQL is only on the internal `db` network, which the API and migration job share. The UI cannot reach it, and the MySQL root account accepts only local connections.
- Only the UI publishes a port. The API is reachable through the UI.
- The UI, API, and MySQL have health checks and restart automatically.

## Backups

The database has no host port, so run the scripts in `scripts/db` from a container on the `db` network. See [Backup and recovery](backup-and-recovery.md) for the settings they need.

```sh
docker run --rm --network dynares-prod_db \
  -e DB_HOST=mysql -e DB_NAME -e DB_USER -e DB_PASSWORD -e BACKUP_DIR=/backups \
  -v "$PWD/scripts/db:/scripts:ro" -v /var/backups/dynares:/backups \
  mysql:8.4 bash /scripts/backup.sh
```
