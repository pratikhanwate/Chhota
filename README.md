# Chhota

[![CI](https://github.com/pratikhanwate/Chhota/actions/workflows/ci.yml/badge.svg)](https://github.com/pratikhanwate/Chhota/actions/workflows/ci.yml)

A URL shortener with custom names, expiry dates and click stats. *Chhota* is Hindi for small.

Built with ASP.NET Core 10, SQL Server, Redis and plain JavaScript.

![Chhota's home page with a list of shortened links and a click chart](docs/screenshot.png)

*Click numbers in the screenshot are sample data.*

## Run it

**Quick look.** Needs only the [.NET 10 SDK](https://dotnet.microsoft.com/download). Links are kept in memory and lost on restart.

```bash
dotnet run --project src/Chhota
```

**With SQL Server and Redis.** Needs Docker.

```bash
docker compose up --build
```

Both serve the app at http://localhost:5080.

## How it works

```mermaid
flowchart LR
    B[Browser] -->|GET /code| A[ASP.NET Core]
    A -->|1. look up| R[(Redis)]
    A -->|2. on a miss| S[(SQL Server)]
    A -->|302| B
    A -.->|click| Q[In-memory queue]
    Q -.->|batches| S
```

## Design decisions

- **Codes come from a sequence, not a hash.** Each link takes the next number from a SQL `SEQUENCE`, which is multiplied modulo 62⁷ and written in Base62. The mapping is one-to-one, so generated codes never collide and need no retry loop. Neighbouring links get codes that look nothing alike. This hides the order from casual view but isn't a security feature.
- **The database settles races for custom names.** A unique constraint decides who gets a name, with no check-then-insert gap.
- **Codes are case-sensitive.** The `Code` column uses a binary collation, because SQL Server's usual default would treat `aB3` and `Ab3` as the same code.
- **Redirects never wait for analytics.** Clicks go into a bounded queue and a background service inserts them in batches, using `OPENJSON` for a single round trip. Under extreme load, clicks are dropped before redirects slow down.
- **302, not 301.** Browsers cache permanent redirects, which would hide repeat clicks and outlive a link's expiry.
- **The cache is optional at runtime.** If Redis fails, lookups fall back to the database. Unknown codes are cached for 30 seconds to absorb bots guessing codes.
- **Little personal data.** Only the time and the referring host are stored, not IP addresses.

## API

| Request | Result |
|---|---|
| `POST /api/urls` | Creates a link. Body: `longUrl`, optional `alias` and `expiresAt` |
| `GET /{code}` | Redirects. 404 if unknown, 410 if expired |
| `GET /api/urls/{code}/stats` | Total clicks, last 14 days, top 5 referrers |
| `GET /health` | Health check |

```bash
curl http://localhost:5080/api/urls \
  -H "Content-Type: application/json" \
  -d '{"longUrl": "https://github.com", "alias": "my-github"}'
```

## Configuration

| Setting | Default | Purpose |
|---|---|---|
| `ConnectionStrings__SqlServer` | empty | Uses in-memory storage when empty |
| `ConnectionStrings__Redis` | empty | Uses an in-process cache when empty |
| `PublicBaseUrl` | request host | Domain used in short links |
| `CreatesPerMinute` | 20 | Limit on new links per IP address |

## Tests

```bash
dotnet test tests/Chhota.Tests
```

The SQL Server test is skipped unless `CHHOTA_TEST_SQL` holds a connection string. CI runs it against a real SQL Server container.

To check the whole stack in Docker, including a restart and a Redis outage:

```bash
bash tests/smoke.sh
```

## Before running this in public

- Set `PublicBaseUrl` and serve it over HTTPS.
- Behind a reverse proxy, configure forwarded headers. Otherwise all visitors share one rate limit.
- Check submitted links against a service such as Google Safe Browsing. Open shorteners attract phishing.
- Add accounts if stats should be private. Anyone who knows a code can see its stats.

## License

[MIT](LICENSE). The Anek Latin font is under the [SIL Open Font License](src/Chhota/wwwroot/fonts/OFL.txt).
