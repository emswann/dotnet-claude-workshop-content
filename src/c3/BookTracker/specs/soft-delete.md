# Soft Delete (Books & Authors)

> Implement **before** `reading-progress.md`, which depends on books never being physically removed.

## 1. Context & scope
Deleting a book or author currently removes the row (and cascades to reviews). Change both to a
**soft delete** so no catalog data is ever lost — reading history and reviews stay in the database.
**In scope:** soft delete for `Book` and `Author`; hiding deleted rows from the API; author-delete rule.
**Out of scope:** restore/undelete (soft delete is one-way), purging, viewing deleted records,
soft delete for reviews.

## 2. API contract
Routes are unchanged; behavior changes.
- `DELETE /api/books/{id}` → `204` (marked deleted) | `404` (no book, or already deleted)
- `DELETE /api/authors/{id}` → `204` | `404` (no author, or already deleted) |
  `409` with message (author still has active books)
- Every other endpoint treats a deleted book/author as **not existing** → `404` where it would for a
  missing id (GET by id, PUT, `/api/books/{id}/reviews`, etc.). Lists exclude deleted rows.
- Creating/updating a book with a deleted author's id → existing `AuthorNotFound` validation problem.

## 3. Data model & persistence
- `Book.DeletedAt` and `Author.DeletedAt`: `DateTimeOffset?`. `null` = active. A timestamp (not a bool)
  so we know *when* it was deleted.
- EF Core global query filters: `HasQueryFilter(x => x.DeletedAt == null)` on `Book` and `Author`.
  All normal queries exclude deleted rows automatically; only explicit `IgnoreQueryFilters()` sees them.
- `Review` gets a matching filter (`r => r.Book!.DeletedAt == null`) so its required navigation to a
  filtered `Book` is consistent (avoids EF warning 10622).
- Repositories' `DeleteAsync` sets `DeletedAt` and saves — **never** calls `Remove`. The existing
  `Review → Book` cascade stays configured but is no longer triggered.
- `DeletedAt` comes from an injected `TimeProvider` (register `TimeProvider.System` in DI) so tests
  can control the clock.
- New EF Core migration `AddSoftDelete` (two nullable columns; no data changes).

## 4. Business rules
- **Delete is one-way.** Deleting an already-deleted row → `404` (it no longer exists to the API).
- **Author delete:** blocked (`409`) while the author has any **active** book. `HasBooksAsync` counts
  active books only (the query filter does this). An author whose books are all deleted can be deleted.
- **Invariant:** an active book never points to a deleted author (guaranteed by the rule above).
- Deleted authors/books keep their relationships; nothing is nulled or reassigned.

## 5. Tests required
Delete book → GET by id `404`, excluded from list, row still exists (`IgnoreQueryFilters`) with
`DeletedAt` set · delete book twice → second `404` · reviews of a deleted book → `404` ·
delete author with active book → `409` with message · delete author whose books are all deleted →
`204` · create/update book with deleted author → `AuthorNotFound` · delete author twice → `404`.
Filter behavior is EF-level, so cover it with Data-layer tests against SQLite in-memory, not only
service tests with fake repositories.

## 6. Prohibitions & acceptance criteria
**Prohibitions:** (1) no physical deletes of `Book` or `Author` rows; (2) no restore endpoint;
(3) no deleted row may be returned by any public endpoint.
**Done when:** all §5 tests pass and existing tests still pass; endpoints honor §2; migration
`AddSoftDelete` applies cleanly; filters live in the `DbContext` (Data), rules in Core services.
