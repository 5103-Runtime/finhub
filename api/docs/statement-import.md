# Statement import

FinHub parses bank statements in the API, not the browser. The user uploads a CSV export, the API picks a mapping from the header (and the account type column, where a bank shares one header across account types) and returns the lines as candidate transactions. Nothing is saved until the user has reviewed and confirmed them.

## Design

- **Parsing is server-side.** One parser, one set of tests, and the duplicate check (FIN-42) runs in the same place as the data.
- **Bank formats are data, not code.** Each export shape is a mapping, one row of `public.statement_mappings`, selected by its header. Supporting a new bank means adding a row and a sample file.
- **Parsing and saving are separate.** Parsing returns candidates and writes nothing, so the review page (FIN-6) can edit them first; the confirmed lines are saved by a second request, all or nothing, under the same duplicate rule as the manual transaction endpoints (FIN-8, FIN-42).
- **Sign convention is the ledger's.** Money in is positive regardless of how the bank writes it; `invert` in the mapping absorbs credit card exports that list charges as positive.
- **CSV only before sprint 5.** The parser sits behind an interface that takes a file stream, so another format is a new implementation, not a change to the endpoint.
- **Only posted rows are imported.** A pending charge can change amount or date, or disappear, before it posts; importing it would double-count once the posted line arrives. The next export carries the posted version, and any status the mapping does not list is skipped the same way.

## Endpoints

`POST /api/statements/parse` takes a `multipart/form-data` body with two fields: `file`, the export, and `accountId`, the account the statement belongs to. It returns the candidates and saves nothing:

```json
{
  "bank": "rbc",
  "accountType": "chequing",
  "skippedRows": 0,
  "transactions": [
    { "statementLine": 2, "transactionDate": "2026-10-01", "description": "DEPOSIT", "amount": 209.77, "balanceAfter": null, "potentialDuplicate": false }
  ]
}
```

`potentialDuplicate` is true when the account already holds a transaction with the same date, description, and amount, the same check `POST /api/transactions` makes before saving (FIN-42), so the review page can warn before the user confirms the line. The endpoint reports the detected bank and account type but does not compare them with the account, since a Scotiabank savings export reads as `chequing`; the review page can show them so a file dropped on the wrong account is caught before anything is saved. The account must belong to the user (404 `account_not_found`), the file must be a `.csv` (400 `unsupported_file_type`), and a request body over 1 MiB is refused with a 400 validation error before it is read; what the parser rejects is listed under [Errors](#errors).

`POST /api/statements/preview` anonymously parses a CSV for preview only. It returns up to 20 candidates and the total count, saves nothing, accepts requests up to 1 MiB, and allows one successful parse per minute per connection peer. Once a preview succeeds, further supported uploads are rejected before parsing until the window expires. Unsupported file types and invalid statements do not use the success quota.

`POST /api/statements/import` saves the confirmed lines into one account in a single request:

```json
{
  "accountId": "4b3b1c2e-8f2a-4e2b-9a1d-0c6f7e5d3a21",
  "transactions": [
    { "statementLine": 2, "transactionDate": "2026-10-01", "description": "DEPOSIT", "amount": 209.77, "balanceAfter": null, "categoryId": null, "confirmPotentialDuplicate": false }
  ]
}
```

Lines keep their `statementLine` and `balanceAfter`, and `categoryId` is optional. The import is all or nothing: a line that matches a transaction the account already holds is refused with 409 `potential_duplicates` naming the `statementLines`, and nothing is saved, unless the line carries `confirmPotentialDuplicate`. Two equal lines in one request both save, since a statement can hold two identical purchases. A category that is neither a system category nor the user's gives 404 `category_not_found` with the `statementLines` that name it, and the account must belong to the user (404 `account_not_found`). The response is 201 with the saved transactions in request order, in the shape `GET /api/transactions` returns.

## Not covered

- Requesting support for a new bank: on an unrecognized header, the UI could collect the bank name and a sample so a mapping can be added.
- Manual column mapping and Administrator editing of mappings (FIN-19).
- USD accounts. RBC's `USD$` column is ignored, so a row with no CAD amount is rejected.

## Sample files

[`test/fixtures/statements/`](../../test/fixtures/statements/) holds an export for every supported layout, with every value replaced but the bank's real header and formatting kept. Never commit a real statement.

| File | Shape |
|---|---|
| `rbc-chequing-statement.csv` | Header row, signed `CAD$` column, no balance |
| `rbc-credit-statement.csv` | Same header; charges negative, payments positive |
| `rbc-mastercard-statement.csv` | Same header; `Account Type` is `MasterCard` |
| `scotiabank-chequing-statement.csv` | Header row, signed `Amount`, running `Balance`, newest first |
| `scotiabank-credit-statement.csv` | Header row, charges positive, payments negative, no balance |

Savings exports share the chequing layout on both banks. RBC names the account type in each row, so its savings exports get the `savings` mapping; a Scotiabank savings export cannot be told from chequing and comes back as `chequing`. The Scotiabank exports put a banner in the `Filter` column of the first data row only; the parser ignores that column.

## Mappings

One row of [`public.statement_mappings`](../../supabase/docs/statement-mappings.md) per bank and account type. Adding a bank is a new row, not code. Administrators manage mappings through `GET`, `POST`, `PUT`, and `DELETE` operations under `/api/admin/statement-mappings`; normal users receive `403`. The API loads the rows on every upload, once the file has a header, and checks each mapping: a blank bank or account type, an unsupported bank or account type format, a date format that cannot read a full date, a blank, null, or repeated list entry, whitespace at either end of a list entry or of the date format, a column outside `match`, a missing required column, an empty `description_columns`, or `account_type_column` and `account_type_values`, or `status_column` and `import_statuses`, not set together. A mapping that fails a check is left out and logged during parsing; create and update operations reject it with `400` and `errorCode: "invalid_mapping"`. If none is usable, the upload fails with a server error. Two mappings whose match lists nest without an account type to tell them apart both stay and are logged; a file whose columns satisfy two mappings at once is rejected as an unknown format. A file whose header fits mappings that do not all read the same account type column is rejected too, whatever its first row says.

| Column | Meaning |
|---|---|
| `match` | Header cells that must all be present to select this mapping. |
| `account_type_column`, `account_type_values` | Optional. Distinguishes exports that share a header, such as RBC `Chequing`, `Savings`, `Visa`, and `MasterCard`. |
| `account_column` | Optional. Column identifying the account a row belongs to. A file that mixes accounts is rejected. |
| `date_column`, `date_format` | .NET format string, parsed with `InvariantCulture`. |
| `description_columns` | Joined with one space, trimmed, flattened to one line, capped at 500. |
| `amount_column` | Signed amount as the bank writes it. |
| `invert` | Flip every sign. Set for credit card exports that list charges as positive. |
| `balance_column` | Running balance column, or null. Follows the same sign convention as the amount after `invert`. |
| `status_column`, `import_statuses` | Optional. Rows whose status is not listed are skipped, so Scotiabank credit imports `posted` and drops `pending`; a row with no status is rejected. |

The `_create_statement_mappings` migration inserts the five mappings below; their values are in [the migration](../../supabase/migrations/20261126230357_create_statement_mappings.sql).

### RBC

Chequing, savings, and credit card share one header and are told apart by `account_type_column`, `Account Type`. Chequing has `account_type_values` of `Chequing`, savings of `Savings`, and credit card of `Visa` and `MasterCard`. Credit card keeps `invert` false, since RBC already writes charges negative.

Export one account at a time; an RBC download holding several accounts is rejected.

### Scotiabank

Chequing and credit card have different headers, so neither mapping has an account type column. Chequing reads `Balance` as its `balance_column`. Credit card sets `invert`, and its `status_column`, `Status`, imports only `posted` rows.

## Errors

The parser stops at the first problem and reports a stable code; the parse endpoint returns it as a 400 carrying `errorCode`, `error`, and `line`, null when none is known. Lines count from the first line of the file.

| Code | When | Line |
|---|---|---|
| `invalid_statement_file` | Empty, blank, or header only, not UTF-8, not well-formed CSV, more than 100,000 rows or 1,000,000 cells, or a mapped column appears twice in the header. | For malformed CSV, where the problem was found. |
| `unknown_statement_format` | No mapping matches the header, two do, or the first row names no supported account type. | None. |
| `invalid_statement_row` | A row has a different number of cells than the header, its date, amount, or description is missing or malformed, or its account type, account number, or status cell is blank. | The row. |
| `multiple_accounts` | A row belongs to a different account than the first row. | The row. |

A row whose status is not blank but not in `import_statuses` is skipped and counted in `skippedRows`; it is not an error.
