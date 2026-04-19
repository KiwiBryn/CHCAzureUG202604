# CHCAzureUGC202604

  Companion code for a Christchurch Azure User Group        presentation on ASP.NET Core caching strategies.
  Each project in the solution is a self-contained Minimal   API demonstrating one caching approach
  against the same SQL Server `[Neighborhood]` table.

  ## Solution layout

  | Project | Caching approach |
  |---------|-----------------|
  | `DIYCache` | `ConcurrentDictionary` — hand-rolled in-process cache |
  | `ResponseCache` | HTTP response caching middleware |
  | `OutputCache` | ASP.NET Core Output Cache |
  | `HTTPHead` | Cache freshness via HTTP HEAD / ETag |
  | `RedisCache` | Direct `IConnectionMultiplexer` +`StackExchange.Redis` |
  | `HybridCache` | `Microsoft.Extensions.Caching.Hybrid`(L1 + optional Redis L2) |
  | `HybridCacheSerialization` | HybridCache with custom serialization |
  | `FusionCache` | ZiggyCreatures FusionCache with Redis backplane and fail-safe |
  | `SummaryCache` | HybridCache variant on a different stored-proc schema (`[Boundary]`) |

  Shared database layer: `DapperExtensions` project at
  `../../DapperExtensions/` (outside this repo root).
  `IDapperContext` / `DapperContext` provide
  `ConnectionReadCreate()` and `ConnectionWriteCreate()`.
  Retry logic lives in `devMobile.Azure.DapperTransient`
  extension methods (`QueryWithRetryAsync`, etc.).

  ## Database

  - SQL Server. Connection strings stored in **User
  Secrets** (never in appsettings).
  - `RedisCache` secret key: `ConnectionStrings:Redis`
  - `HybridCache` / `SummaryCache` secret key:
  `ConnectionStrings:RedisConnectionString`
  - Most projects query the `[Neighborhood]` table with inline SQL.
  - `SummaryCache` is the exception — it uses stored
  procedures: `[Boundary].[ListByName]` and`[Boundary].[ForName]`.

  ## Conventions

  - All projects target **net10.0**, nullable enabled,
  implicit usings enabled.
  - Minimal API only — no controllers.
  - Cache keys and tags should be defined as local
  functions at the top of `Program.cs`, not as inline
  string literals repeated throughout handlers.
  - DELETE handlers must accept `CancellationToken` for
  consistency with GET handlers.
  - TTLs and cache options belong in `appsettings.json` / User Secrets, not hardcoded.
  - Prefer stored procedures over inline SQL (SummaryCache is the reference implementation).
  - Use `using var` (not `using (var ...)`) for connection scopes.

  ## Running a project

  Set the startup project in the IDE, or:

  dotnet run --project RedisCache

  Each project runs independently. Redis is optional for HybridCache (falls back to L1 only).
  FusionCache requires Redis — it will throw on startup if the connection string is absent.

  ## What NOT to change

  These projects are presentation samples. Keep each
  `Program.cs` self-contained and short.
  Do not introduce controllers, additional middleware, or
  abstractions that obscure the caching pattern
  being demonstrated. The point is that each file is
  readable top-to-bottom in a slide deck.

  ---
  A few notes on what's included and why:

  - The "What NOT to change" section is the most important
   for an AI assistant — it prevents well-intentioned
  refactoring that would undermine the educational
  purpose.
  - Conventions captures the patterns you've established
  (key functions, CancellationToken, config-driven TTLs)
  so they don't need to be re-reviewed on every project.
  - The stored proc vs inline SQL split is called out
  explicitly because it's currently inconsistent and easy
  to miss.
  - Connection string key names are documented because
  they differ between projects — a common source of
  confusion.