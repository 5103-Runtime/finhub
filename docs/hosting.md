# Hosting

FinHub is hosted as one container. The API serves the built web app from the same origin as `/api/`, so the browser needs no CORS and the sign-in cookies stay first-party.

## Build the image

From the repository root:

```powershell
docker build -t finhub .
```

- The image holds the published API, with the built web app in the `wwwroot` folder beside it.
- It runs as a non-root user and listens on port `8080`.

## Settings

The host sets these as environment variables. Never put the values in the image or in a committed file.

| Variable | Value |
| --- | --- |
| `ConnectionStrings__Supabase` | The PostgreSQL connection string. |
| `Supabase__Url` | The Supabase project URL. |
| `Supabase__PublishableKey` | The Supabase publishable key. |
| `Supabase__PasswordResetRedirectUrl` | `https://<your-domain>/reset-password`. See [Password reset redirect](../api/README.md#password-reset-redirect). |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` when the host's proxy ends TLS. See [Behind a proxy](#behind-a-proxy). |

## Behind a proxy

Most hosts end TLS at their own proxy and pass the request to the container over HTTP. Set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` there, so the API reads the client's address and the original scheme from the proxy's headers. Without it:

- No response carries `Strict-Transport-Security`, because the API only ever sees HTTP.
- Every user shares one rate limit, because every request appears to come from the proxy.

Set it only when the container can be reached through the proxy alone. The API then trusts those headers from any caller, so a client that reaches the container directly can claim any address and avoid the rate limit.

The API does not redirect HTTP to HTTPS. Turn that on at the host.

## Health check

`GET /api/health` returns `200` once the API is up. It does not check the database.

The image has no shell, so use the host's HTTP probe, not a command run inside the container.

## Read-only file system

The container runs with a read-only root file system, no Linux capabilities and no new privileges, as long as `/tmp` is writable. The PDF export needs it.

```powershell
docker run --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges --env-file .env -p 8080:8080 finhub
```

## Run it locally

Copy `.env.template` to `.env` and fill in the placeholders. The file holds one `VARIABLE=value` per line with no quotes. Git and the image build both ignore `.env`.

```powershell
docker run --rm --env-file .env -p 8080:8080 finhub
```

Then open http://localhost:8080.
