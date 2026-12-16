# API

ASP.NET Core Web API (.NET 10) using controllers.

## Conventions

- Every endpoint lives under `/api/`.
- Write routes out in full and in lowercase: `[Route("api/transactions")]`, not `[Route("api/[controller]")]`.
- Secrets (connection strings, JWT keys) go in user-secrets, never in committed files.
- Every response under `/api/` is sent with `Cache-Control: no-store`.
- An error that nothing else handled returns `500` with `errorCode: "server_error"`.

## Local Secrets

The project is configured with the user-secrets ID `supabase-api`. Set all local API values from the repository root:

```powershell
dotnet user-secrets set "ConnectionStrings:Supabase" "Host=aws-0-us-east-1.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.bwvnqbuxainfmeumnjci;Password=<DB_PASSWORD>;SSL Mode=Require;No Reset On Close=true;Max Auto Prepare=0" --project api/FinHub.Api
dotnet user-secrets set "Supabase:Url" "https://bwvnqbuxainfmeumnjci.supabase.co" --project api/FinHub.Api
dotnet user-secrets set "Supabase:PublishableKey" "<SUPABASE_PUBLISHABLE_KEY>" --project api/FinHub.Api
```

The PostgreSQL connection string is used by EF Core, while the URL and publishable key are used to call Supabase Auth. Never use a service-role key in the frontend or commit any secret values.

## Password reset redirect

The password reset email links back to the web app. Set the page it should open with `Supabase:PasswordResetRedirectUrl`:

- Local development: already set to `http://localhost:5173/reset-password` in `appsettings.Development.json`.
- Deployment: set `Supabase__PasswordResetRedirectUrl` (or `Supabase:PasswordResetRedirectUrl`) to `https://<your-domain>/reset-password`.

The URL must also be listed under **Authentication > URL Configuration > Redirect URLs** in the Supabase dashboard. If it isn't, Supabase ignores the redirect and sends users to the project's Site URL instead.

If the setting is missing, the API logs a warning and the email link falls back to the Site URL.

## Tests

Unit tests live in `FinHub.Api.Tests` and run against the sample statements under `test/fixtures/statements`:

```powershell
dotnet test api/FinHub.Api.Tests
```

## Rate limits

Register, login, forgot-password and update-password calls are limited per client IP. The production values live in `appsettings.json` under `RateLimiting:Auth` (10 requests per 60 seconds).

Anonymous statement previews are limited per connection peer under `RateLimiting:GuestPreview` (one successful parse per 60 seconds). Once a preview succeeds, further supported uploads are rejected before parsing until the window expires. Unsupported file types and invalid statements do not use the success quota.

Adjust either limit per environment without a code change:

- Local development: add the corresponding `RateLimiting` section to `appsettings.Development.json`.
- CI and deployment: set `RateLimiting__Auth__PermitLimit`, `RateLimiting__Auth__WindowSeconds`, `RateLimiting__GuestPreview__PermitLimit`, and `RateLimiting__GuestPreview__WindowSeconds` as environment variables.

All four keys are required and must be positive; the API refuses to start otherwise. A rejected call returns `429` with a `Retry-After` header and `errorCode: "rate_limited"`.

## Serving the web app

When the web root (a `wwwroot` folder beside the published API) holds a built web app, the API serves it from the same origin as `/api/`:

- A file that exists is returned as is. Files under `/assets/` are sent with `Cache-Control: public, max-age=31536000, immutable`. Every other file is sent with `no-cache`, so a browser checks it again on each load.
- A `GET` or `HEAD` for any other path that is not under `/api/` and has no file extension returns `index.html`, so a deep link such as `/transactions` loads the app and its router takes over.
- Text files such as HTML, scripts, styles and SVG are compressed with Brotli or gzip when the browser accepts it. Fonts and images are sent as they are.
- Paths under `/api/` are never answered with the web app, and their responses are not compressed. An unknown one is still a `404`.

A development checkout has no web root, so none of this is active: Vite serves the web app and proxies `/api/` to the API.

The container image is built this way. See [Hosting](../docs/hosting.md).

## Security headers

Every response carries `X-Content-Type-Options: nosniff` and `Referrer-Policy: strict-origin-when-cross-origin`.

- The web app's files are sent with a `Content-Security-Policy` that lets the page load scripts, styles, fonts, images and data from its own origin only. Inline styles are allowed because the component library adds its styles as it runs. Inline scripts and `eval` are not.
- Every other response is sent with `default-src 'none'; frame-ancestors 'none'`: it has nothing to load and no reason to be framed.
- Outside Development, a response over HTTPS carries `Strict-Transport-Security: max-age=31536000`. Behind a proxy that ends TLS, the API only sees HTTPS when forwarded headers are enabled (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`).

## Administrator APIs

These endpoints are restricted to authenticated administrators with an application profile role of `administrator`. Normal users receive `403` with `errorCode: "administrator_required"`.

### User management

- `GET /api/admin/users` returns a page of application users with `items`, `totalCount`, `userCount`, `administratorCount`, `page`, and `pageSize`. `page` is zero-based and defaults to `0`; `pageSize` defaults to `25` and must be between `1` and `100`. Optional `search` performs a case-insensitive search across names, email, role, and ID. Optional `sortBy` values are `email`, `firstName`, `lastName`, `preferredName`, `role`, `createdAt`, and `updatedAt`; `sortOrder` accepts `asc` or `desc`.
- `GET /api/admin/users/{id}` retrieves one application user.
- `PATCH /api/admin/users/{id}` enables or disables one user's account. The body is `{ "isEnabled": true }` or `{ "isEnabled": false }`, and the response is the updated user.

When both sorting parameters are omitted, the list is ordered by creation time, oldest first. A supplied `sortBy` defaults to descending order; `sortOrder` requires `sortBy`. Missing or unsupported sorting parameters return `400` with `errorCode: "missing_sort_field"`, `"invalid_sort_field"`, or `"invalid_sort_order"`.
Invalid page values return `400` with `errorCode: "invalid_page"`; invalid page sizes return `400` with `errorCode: "invalid_page_size"`. Pages beyond the last matching result return the last available page (or page `0` when no users match).

Responses include the user's email from Supabase Auth alongside their application profile. An unknown user ID returns `404` with `errorCode: "user_not_found"`. Each user includes `isEnabled`. Disabling an account sets the Supabase Auth ban on the user (`auth.users.banned_until`). Supabase Auth then refuses the sign-in with `errorCode: "user_banned"`, calls made with a session that already exists return `403` with `errorCode: "account_disabled"`, and `GET /api/auth/session` reports the user as signed out. An administrator cannot disable their own account; that returns `400` with `errorCode: "cannot_disable_own_account"`.

### Statement mappings

- `GET /api/admin/statement-mappings` lists all mappings ordered by bank and account type.
- `POST /api/admin/statement-mappings` creates a mapping.
- `PUT /api/admin/statement-mappings/{bank}/{accountType}` replaces an existing mapping identified by its bank and account type.
- `DELETE /api/admin/statement-mappings/{bank}/{accountType}` deletes a mapping.

Create and update requests reject catalog validation problems with `400` and `errorCode: "invalid_mapping"`. Duplicate bank/account-type keys return `409` with `errorCode: "mapping_conflict"`; an unknown update or delete target returns `404` with `errorCode: "statement_mapping_not_found"`.

When a relational write conflicts with another concurrent mapping change, the API returns `409` with `errorCode: "statement_mapping_write_conflict"` and asks the caller to retry.

## Related Documentation

See the [root README](../README.md) to run it.

See [Statement import](docs/statement-import.md) for how uploaded statements are parsed.
