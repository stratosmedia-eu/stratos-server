# Stratos.Database.Sqlite

The SQLite database provider of Stratos Media Server (DECISIONS.md D-15). It is the default: a server
with no database configuration keeps everything in one file, `{DataDir}/database/stratos.db`.
`Database:ConnectionString` (a `Microsoft.Data.Sqlite` connection string) puts the file somewhere else.

PostgreSQL is the reference dialect. A schema change is designed there first, then ported here under the
same migration number and name, with the same tables, columns, and constraint names.

## Type mapping

SQLite has four storage types. Every table is `STRICT`, so a column holds only its declared type.

| In the domain / PostgreSQL | In SQLite | Stored as | Who converts |
|---|---|---|---|
| `Guid` / `uuid` | `TEXT` | lower case with hyphens: `0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f` | `GuidHandler` |
| `DateTimeOffset` / `timestamptz` | `TEXT` | UTC, always 27 characters: `2026-10-10T12:30:00.000000Z` | `UtcDateTimeOffsetHandler` |
| `DateOnly` / `date` | `TEXT` | `YYYY-MM-DD`, checked by `GLOB` for the shape and by `date(x) IS x` for the calendar (an impossible date such as `2026-02-31` is refused, as PostgreSQL's `date` refuses it); no time zone (VID-08) | `DateOnlyHandler` |
| `ExternalIds`, settings / `jsonb` | `TEXT` | JSON, checked with `json_valid` | `ExternalIdsHandler` |
| `Guid[]`, `string[]` / `uuid[]`, `text[]` | `TEXT` | a JSON array: `["4k","hdr"]` | `JsonArrayHandler<T>` |
| `bool` / `boolean` | `INTEGER` | `0` or `1`, with a `…_is_boolean` check | the driver |
| `int`, `long` / `integer`, `bigint` | `INTEGER` | | the driver |
| `double` / `double precision` | `REAL` | | the driver |
| `byte[]` / `bytea` | `BLOB` | | the driver |
| enums / `text` + `CHECK … IN` | `TEXT` + `CHECK … IN` | the camelCase text the API uses | the repository |

What follows from it:

- **Text order is the right order.** UUIDv7 keys in lower case sort by creation time, and the fixed-width
  UTC timestamps sort by time. `ORDER BY id`, `ORDER BY date_added`, and `updated_at >= created_at`
  work on the text as it is. Never write a timestamp in another format, and never with `datetime('now')`:
  times come from the server's clock, through the handler.
- **Timestamps keep microseconds**, like PostgreSQL, so a value reads back the same from both providers.
- **An array parameter is one JSON value.** A list test is written
  `WHERE id IN (SELECT value FROM json_each(@Ids))`, not `IN @Ids`.
- **Dapper's type handlers are process-wide**, so one process runs one provider. The handlers of the two
  providers cannot be registered together.

## Connections

Every connection comes from `SqliteConnections`, the migration runner's included. Each one has:

- **foreign keys on** (SQLite leaves them off unless a connection asks);
- the **write-ahead log** (`journal_mode = WAL`, stored in the file), so readers and one writer work at
  the same time. The file has two companions, `stratos.db-wal` and `stratos.db-shm`; a backup copies all
  three, or uses SQLite's backup;
- `synchronous = NORMAL`: a power cut cannot corrupt the file, it can only lose the last commits;
- a **busy timeout** of 30 seconds (`Default Timeout` in the connection string changes it): a statement
  waits that long for another connection's write lock;
- the text rules below.

Write transactions start with `BEGIN IMMEDIATE` (the driver's default for `BeginTransaction()`), so two
writers queue up instead of failing halfway through.

## Text: `stratos_unicode` and `stratos_lower()`

SQLite orders text byte by byte and changes the case of ASCII letters only: "Čarobnjak" would sort after
"Zorro", and "ČOKOLADA" would not match "čokolada". The provider registers on every connection:

- the collation **`stratos_unicode`**: linguistic order from the machine's ICU data (the general Unicode
  order, not one language's alphabet). `sort_title` columns declare it, so `ORDER BY sort_title` and the
  paging index use it without saying so. For other columns write `ORDER BY name COLLATE stratos_unicode`;
- the function **`stratos_lower(text)`**: lower case for every letter. Names that are unique whatever
  their casing have a unique index on `stratos_lower(name)`; look them up the same way.

Consequences:

- A tool that opens the file without them (the `sqlite3` shell) can read it, but cannot write to tables
  whose indexes use them, and cannot sort by `sort_title`.
- An index is only correct for the order it was built with. The version of the collation data is kept in
  the file (`PRAGMA user_version`, used for nothing else), and when it changes, for example after an
  operating system upgrade, the indexes that use the collation are rebuilt at the next start
  (`SqliteDatabaseFile`).
- The server must not run with `InvariantGlobalization`, and a container image needs ICU: without it the
  collation falls back to byte order.

## Rules SQLite cannot express like PostgreSQL

- **A unique rule is a named unique index**, never a table constraint, because SQLite keeps no name for a
  table-level `UNIQUE`.
- **Which rule a statement broke** is read with `SqliteViolation.ReadAsync(exception, connection)`. It
  returns the same constraint names as PostgreSQL for checks, unique indexes, and primary keys
  (`{table}_pkey`). **SQLite never says which foreign key failed**: a repository whose statement can break
  more than one decides from the statement, or checks first.
- **A constraint cannot be changed in place.** SQLite has no `ALTER TABLE … ADD/DROP CONSTRAINT`, so a
  migration that widens a `CHECK` (a new enum value) rebuilds the table: create the new table, copy the
  rows, drop the old one, rename, recreate the indexes. Put `PRAGMA defer_foreign_keys = ON;` at the top
  of such a script, so the foreign keys are checked when its transaction commits.
- **Patterns**: `GLOB '[A-Z][A-Z]'` where PostgreSQL has `~ '^[A-Z]{2}$'`.
