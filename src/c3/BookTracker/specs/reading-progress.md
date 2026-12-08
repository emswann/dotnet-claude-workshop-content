# Reading Progress

> Depends on `soft-delete.md` (implement that first). Books are never physically deleted, so
> reading history is always kept.

## 1. Context & scope
Books are **checked out** for reading, library-style. Each checkout is one **reading** record that
tracks current page, status, and start/end dates. When a reading ends (completed or returned) the
record is closed but kept, and the book becomes available again. Closed readings form the book's history.
**In scope:** request (check out), progress updates, return, current reading, history, available-books
list; checked-out rules for book update/delete; business rules.
**Out of scope:** per-user progress (no user concept — a checked-out book is taken for everyone),
audit of individual edits within a reading, partial-page tracking, restoring deleted books.

## 2. API contract
All errors return ProblemDetails with a message. Deleted books (see `soft-delete.md`) count as not found.

| Method & route | Success | Errors |
|---|---|---|
| `GET /api/books/available` | `200 BookDto[]` — active books with no open reading, ordered by `Id` | — |
| `POST /api/books/{id}/reading-progress` (no body) | `201 ReadingProgressDto` + `Location` → GET below | `404` no book · `400` book has `TotalPages <= 0` · `409` book already checked out |
| `GET /api/books/{id}/reading-progress` | `200 ReadingProgressDto` (the open reading) | `404` no book, or no open reading |
| `PUT /api/books/{id}/reading-progress` body `{ currentPage?, status? }` | `200 ReadingProgressDto` | `400` rule violation · `404` no book, or no open reading |
| `DELETE /api/books/{id}/reading-progress` (return) | `200 ReadingProgressDto` (the closed `Returned` reading) | `404` no book, or no open reading |
| `GET /api/books/{id}/reading-progress/history` | `200 ReadingProgressDto[]` — all readings, newest first (`Id` desc); empty if none | `404` no book |

**Changes to existing book endpoints** (checked-out rules, §4):
- `PUT /api/books/{id}` → additionally `409` while the book is checked out.
- `DELETE /api/books/{id}` → additionally `409` while the book is checked out.

`/api/books/available` does not clash with `/api/books/{id:int}` because of the `int` route constraint.

**`ReadingProgressDto`:** `{ id, bookId, status, currentPage, totalPages, startedOn, endedOn }`.
`status` is serialized as a string (`"WantToRead"`, `"Reading"`, `"Completed"`, `"Returned"`);
`totalPages` is read from the book; dates are `DateOnly?` (`yyyy-MM-dd`).

## 3. Data model & persistence
- `ReadingProgress`: `Id`, `BookId` (FK → Books), `Status`, `CurrentPage`, `StartedOn` (`DateOnly?`),
  `EndedOn` (`DateOnly?`). **Many rows per book** (one per reading).
- **At most one open reading per book:** filtered unique index on `BookId` where
  `Status IN ('WantToRead','Reading')`.
- `TotalPages` is **not stored** — it derives from `Book.TotalPages` (safe because the book cannot be
  edited while checked out). A closed reading's `CurrentPage` records how far the reader got.
- Status stored as a string. No separate `ReturnedOn`/`FinishedOn` — `EndedOn` covers both end
  states and `Status` says how it ended.
- Matching query filter `rp => rp.Book!.DeletedAt == null` (consistent with `Book`'s soft-delete filter).
- New EF Core migration `AddReadingProgress`.
- Dates come from an injected `TimeProvider`, as UTC dates (`DateOnly.FromDateTime(now.UtcDateTime)`).

## 4. Business rules

**Statuses.** Open: `WantToRead`, `Reading`. Closed (terminal for that row): `Completed`, `Returned`.
A book is **checked out** while it has an open reading, and **available** otherwise.

**Request (POST).** Creates a reading with `Status = WantToRead`, `CurrentPage = 0`, no dates.
Rejected if the book is already checked out (`409`) or `Book.TotalPages <= 0` (`400`).
Re-reading a book creates a **new** row — closed rows are never reopened.

**Update (PUT)** applies to the open reading only. At least one field required, else `400`.
- `currentPage`, if present: `0 <= currentPage <= Book.TotalPages`, else `400`.
- `status`, if present: only `"Completed"` is accepted (case-insensitive). Any other value —
  including `"Reading"`, `"WantToRead"`, `"Returned"`, or unknown — is `400`. (`Returned` is via DELETE.)
- Resulting state, evaluated in order:
  1. `status == Completed` **or** `currentPage == TotalPages` → **Completed**:
     `CurrentPage = TotalPages` (forced, overriding any sent page), `StartedOn ??= today`, `EndedOn = today`.
     Allowed directly from `WantToRead` (both dates become today).
  2. `currentPage > 0` → **Reading**: if coming from `WantToRead`, set `StartedOn = today`.
     Already `Reading` → just update the page (moving backward is allowed; `StartedOn` unchanged).
  3. `currentPage == 0` → page set to 0; status unchanged (`WantToRead` stays `WantToRead`;
     `Reading` stays `Reading`).

**Return (DELETE).** Closes the open reading (from `WantToRead` or `Reading`):
`Status = Returned`, `EndedOn = today`, `CurrentPage` and `StartedOn` kept as-is.

**Checked-out rules (book endpoints).** While a book is checked out:
- No updates to the book at all (`PUT /api/books/{id}` → `409`), even if nothing would change.
- The book cannot be deleted (`DELETE /api/books/{id}` → `409`).
- Implemented in `BookService` via a repository query (`IReadingProgressRepository.HasOpenAsync(bookId)`); add a
  `CheckedOut` outcome to `BookMutationResult` and replace `DeleteAsync`'s `bool` with a delete-status
  enum (following `AuthorDeleteStatus`).

**Invariants:** `0 <= CurrentPage <= TotalPages`; `Completed ⇒ CurrentPage == TotalPages`;
`EndedOn` set iff closed; `StartedOn <= EndedOn` when both set; `Reading ⇒ StartedOn` set.

**Concurrency:** if two requests race to open a reading, the filtered unique index rejects the
second; catch the `DbUpdateException` and return `409`.

## 5. Tests required
**Request:** creates `WantToRead`/page 0/no dates · `409` when already checked out · `400` when
`TotalPages <= 0` · `404` for missing/deleted book · new row after a `Completed` or `Returned` reading.
**Update:** valid in-range page · page `< 0` and `> TotalPages` rejected · boundaries 0 and `TotalPages`
accepted · `WantToRead` + page > 0 → `Reading`, `StartedOn` set · `Reading` page update keeps
`StartedOn` · reaching `TotalPages` → `Completed`, `EndedOn` set · `status: Completed` at a lower page
forces page to `TotalPages` · `WantToRead` → `Completed` sets both dates to today · `status` other than
`Completed` rejected · empty body rejected · `404` when no open reading.
**Return:** from `Reading` and from `WantToRead` → `Returned`, `EndedOn` set, page kept · `404` when
no open reading.
**Closed rows:** cannot be updated or returned (no open reading → `404`).
**Queries:** GET open reading `404` when none · history newest first, includes closed readings ·
available list excludes checked-out and deleted books.
**Checked-out rules:** book PUT `409` (including a no-change PUT) · book DELETE `409` · both succeed
once the reading is closed.
Use a fake `TimeProvider` for all date assertions.

## 6. Prohibitions & acceptance criteria
**Prohibitions:** (1) a closed reading (`Completed`/`Returned`) is never modified or reopened;
(2) at most one open reading per book; (3) `CurrentPage` may never exceed `TotalPages` or be negative;
(4) a checked-out book cannot be updated or deleted; (5) clients never set dates or `Returned`
via PUT.
**Done when:** all §5 tests pass and existing tests still pass; endpoints honor §2; reading
state-transition rules live in Core (new `Core/Domain` folder), data access in Data.
