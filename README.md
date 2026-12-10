# OfflineSql

An ADO.NET-based library that enables SQL Server clients to operate
offline and synchronize their changes once connectivity is restored. It
provides automatic conflict detection and resolution through built-in
strategies, while allowing developers to implement custom resolution
logic for application-specific requirements.

------------------------------------------------------------------------

## Problems Offline Operations Can Cause

Allowing clients to work offline introduces data consistency challenges
when their changes are synchronized with the server.

OfflineSql is designed to detect and handle three main scenarios:

### 1. Multiple Inserts

Multiple clients may insert records independently while offline,
potentially resulting in duplicate or conflicting data when their
changes are synchronized.

### 2. Stale Updates

A client may update a record using outdated data while another client
has already modified that record on the server. OfflineSql detects these
conflicting updates and allows them to be resolved.

### 3. Updating Deleted Records

A client may attempt to update a record that was deleted by another
client while they were offline. OfflineSql detects this conflict and
handles it through the configured resolution strategy.

------------------------------------------------------------------------

## Conflict Resolution

OfflineSql uses **Last-Writer-Wins (LWW)** as its default conflict
resolution strategy, automatically resolving conflicts in favor of the
latest update.

Developers can also implement custom conflict resolution logic to handle
application-specific requirements and control how conflicts are
resolved.

------------------------------------------------------------------------

## Getting Started

### 1. Prepare Your Database

Every table managed by OfflineSql must include two additional columns:

-   `OfflineSqlRowVersion`: A SQL Server `ROWVERSION` column used for
    optimistic concurrency control.
-   `OfflineSqlRowGuid`: A `UNIQUEIDENTIFIER` column used to uniquely
    identify records across offline operations.

**Example:**

``` sql
CREATE TABLE [Users]
(
    Id INT PRIMARY KEY,
    Name NVARCHAR(100) NOT NULL,
    OfflineSqlRowVersion ROWVERSION,
    OfflineSqlRowGuid UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID()
);
```

### 2. Initialize the OfflineSql Client

Initialize the OfflineSql client using your SQL Server connection string
instead of managing the connection directly.

``` csharp
string connectionString = "<YOUR_CONNECTION_STRING>";

using var offlineSql = new OfflineSql.AdoNet.SqlExecuter.OfflineSql(
    connectionString
);
```

### 3. Perform Database Operations

OfflineSql provides safe database operations that track changes and
detect concurrency conflicts.

**Insert a record:**

``` csharp
const string tableName = "Users";

var user = new Dictionary<string, object>
{
    ["Id"] = 105,
    ["Name"] = "John Doe"
};

var result = offlineSql.SafeInsert(tableName, user);
```

**Update a record:**

Use the row version returned by the previous operation to ensure that
the update is based on the expected version.

``` csharp
var currentRowVersion = result.CurrentRowVersion;

user["Name"] = "John Updated";

result = offlineSql.SafeUpdate(
    tableName,
    user,
    $"Id = {user["Id"]}",
    currentRowVersion
);
```

### 4. Detect and Resolve Conflicts

OfflineSql tracks detected conflicts and allows you to resolve them
using the configured resolution strategy.

``` csharp
if (offlineSql.ConflictsExist)
{
    offlineSql.ResolveConflicts();
}
```

By default, OfflineSql uses **Last-Writer-Wins (LWW)**. You can also
implement custom conflict resolution strategies to handle
application-specific requirements.

------------------------------------------------------------------------

## Limitations

To help ensure reliable change tracking and conflict detection,
OfflineSql's safe methods currently have some limitations:

-   **Triggers:** Operations involving database triggers are not
    supported by the safe methods.
-   **Transactions:** Custom transaction workflows are not supported by
    the safe methods.
-   **Complex Queries:** Queries involving advanced SQL constructs, such
    as common table expressions (CTEs) using `WITH`, are not supported
    by the safe methods.

### Unsafe Methods

For scenarios that require functionality beyond the supported safe
operations, OfflineSql exposes the following methods:

-   `ExecuteUnsafeQuery()`: Executes SQL queries that are not supported
    by the safe query methods.
-   `ExecuteUnsafeTransaction()`: Executes custom SQL transactions.

> **Warning:** Unsafe methods bypass OfflineSql's built-in change
> tracking and conflict detection mechanisms. Changes made through these
> methods may not be tracked or synchronized correctly. Use them
> carefully.

------------------------------------------------------------------------

## Important Notes

-   Replace `<YOUR_CONNECTION_STRING>` with the connection string for
    your SQL Server database.
-   The examples above assume that `SafeInsert` returns a result
    containing `CurrentRowVersion`.
-   Ensure that the tables you want OfflineSql to manage contain both
    required columns.
