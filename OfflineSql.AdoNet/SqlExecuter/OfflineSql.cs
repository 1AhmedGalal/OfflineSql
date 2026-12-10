using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.ConflictResolution;
using OfflineSql.AdoNet.Entities;
using OfflineSql.AdoNet.SqlResult;
using OfflineSql.AdoNet.Types;
using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;

namespace OfflineSql.AdoNet.SqlExecuter
{
    /// <summary>
    /// Executes SQL Server operations with optimistic concurrency tracking via <c>OfflineSqlRowVersion</c>
    /// and <c>OfflineSqlRowGuid</c>, recording synchronization conflicts for later resolution.
    /// </summary>
    public sealed class OfflineSql : IDisposable
    {
        /// <summary>
        /// The SQL Server connection string used to open database connections.
        /// </summary>
        private string _connectionString;

        /// <summary>
        /// Maps entity <see cref="Guid"/> identifiers to concurrent bags of detected <see cref="Conflict"/> entries.
        /// </summary>
        private ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> _conflicts;

        /// <summary>
        /// The active strategy used to resolve recorded conflicts in <see cref="ResolveConflicts"/>.
        /// </summary>
        private IResolutionStrategy _resolutionStrategy;

        /// <summary>
        /// Indicates whether safe write commands (<see cref="SafeInsert"/>, <see cref="SafeUpdate"/>, <see cref="SafeDelete"/>)
        /// are currently permitted to execute.
        /// </summary>
        private bool _canExecuteSafeCommand;

        /// <summary>
        /// Gets a value indicating whether any unresolved synchronization conflicts are currently recorded.
        /// </summary>
        public bool ConflictsExist => _conflicts.Count > 0;

        /// <summary>
        /// Gets the dictionary of recorded synchronization conflicts keyed by entity <see cref="Guid"/>.
        /// </summary>
        public ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> Conflicts { get => _conflicts; }

        /// <summary>
        /// Initializes a new instance of <see cref="OfflineSql"/> using the default Last-Writer-Wins (LWW) conflict resolution strategy
        /// after validating the database schema.
        /// </summary>
        /// <param name="connectionString">The SQL Server connection string for the target database.</param>
        public OfflineSql(string connectionString)
        {
            _connectionString = connectionString;
            TableStructureCheck();
            _resolutionStrategy = new LWWResolutionStrategy();
            _conflicts = new ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>();
            _canExecuteSafeCommand = true;
        }

        /// <summary>
        /// Initializes a new instance of <see cref="OfflineSql"/> with the specified conflict resolution strategy type
        /// and optional custom callback after validating the database schema.
        /// </summary>
        /// <param name="connectionString">The SQL Server connection string for the target database.</param>
        /// <param name="resolutionStrategyType">The conflict resolution strategy type to configure.</param>
        /// <param name="resolveFunc">
        /// Optional callback delegate used when configuring a custom conflict resolution strategy.
        /// </param>
        public OfflineSql(string connectionString, ResolutionStrategyType resolutionStrategyType, Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> resolveFunc = null!)
        {
            _connectionString = connectionString;

            TableStructureCheck();

            if (resolutionStrategyType == ResolutionStrategyType.LWW)
                _resolutionStrategy = new LWWResolutionStrategy();
            else
                _resolutionStrategy = new CustomResolutionStrategy(resolveFunc);

            _conflicts = new ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>();
            _canExecuteSafeCommand = true;
        }

        /// <summary>
        /// Initializes a new instance of <see cref="OfflineSql"/> using a custom conflict resolution delegate
        /// after validating the database schema.
        /// </summary>
        /// <param name="connectionString">The SQL Server connection string for the target database.</param>
        /// <param name="resolveFunc">
        /// A delegate invoked during conflict resolution that receives recorded conflicts and returns a <see cref="Result"/>.
        /// </param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="resolveFunc"/> is <see langword="null"/>.</exception>
        public OfflineSql(string connectionString, Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> resolveFunc)
        {
            _connectionString = connectionString;
            TableStructureCheck();
            _resolutionStrategy = new CustomResolutionStrategy(resolveFunc);
            _conflicts = new ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>();
            _canExecuteSafeCommand = true;
        }

        /// <summary>
        /// Inserts a row into the specified table and returns the newly generated <c>OfflineSqlRowVersion</c>,
        /// or records a <see cref="ConflictType.InsertDuplicateKey"/> conflict if a unique or primary key violation occurs.
        /// </summary>
        /// <param name="tableName">The name of the target table.</param>
        /// <param name="data">A dictionary mapping column names to values to insert.</param>
        /// <returns>
        /// A <see cref="Result"/> containing the inserted row version on success, the recorded <see cref="Conflict"/>
        /// on duplicate key conflict, or error details on failure.
        /// </returns>
        public Result SafeInsert(string tableName, Dictionary<string, object> data)
        {
            while (!_canExecuteSafeCommand) ;

            var sqlConnection = new SqlConnection(_connectionString);

            if (data == null || data.Count == 0)
            {
                return new Result(ResultType.Failed, "Insert data cannot be empty.", null, Array.Empty<byte>());
            }

            string safeTable = SqlQueryHelper.SanitizeIdentifier(tableName);
            var columns = data.Keys.Select(SqlQueryHelper.SanitizeIdentifier).ToList();
            var parameterNames = data.Keys.Select((_, i) => $"@p{i}").ToList();

            string insertSql =
                $"INSERT INTO {safeTable} ({string.Join(", ", columns)}) " +
                $"OUTPUT INSERTED.[OfflineSqlRowVersion] " +
                $"VALUES ({string.Join(", ", parameterNames)});";

            try
            {
                // 1) Try to insert the data into table and read back the generated OfflineSqlRowVersion
                OpenConnection(sqlConnection);
                byte[] insertedRowVersion = Array.Empty<byte>();

                using var command = new SqlCommand(insertSql, sqlConnection);
                SqlQueryHelper.AddParameters(command, data.Values.ToList());

                using (SqlDataReader reader = command.ExecuteReader())
                {
                    if (reader.Read() && !reader.IsDBNull(0))
                    {
                        byte[] rawVersion = (byte[])reader[0];
                        insertedRowVersion = SqlQueryHelper.DeepCopyRowVersion(rawVersion);
                    }
                }

                CloseConnection(sqlConnection);

                return new Result(ResultType.Success, null, null, insertedRowVersion);
            }
            catch (SqlException ex) when (ex.Number == 2627 || ex.Number == 2601)
            {
                // 2) If insertion fails due to a conflict, add this query to the conflict bag but turn the query into an update query
                try
                {
                    OpenConnection(sqlConnection);

                    List<string> keyColumns = GetPrimaryOrUniqueKeyColumns(safeTable);
                    string lookupWhere = SqlQueryHelper.BuildKeyColumnWhere(keyColumns, data);
                    string selectSql = $"SELECT TOP (1) [OfflineSqlRowGuid], [OfflineSqlRowVersion] FROM {safeTable} WHERE {lookupWhere};";

                    Guid rowGuid = Guid.NewGuid();
                    byte[] currentRowVersion = Array.Empty<byte>();

                    using (var selectCmd = new SqlCommand(selectSql, sqlConnection))
                    using (SqlDataReader reader = selectCmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            if (!reader.IsDBNull(0))
                                rowGuid = reader.GetGuid(0);

                            if (!reader.IsDBNull(1))
                                currentRowVersion = SqlQueryHelper.DeepCopyRowVersion((byte[])reader[1]);
                        }
                    }

                    CloseConnection(sqlConnection);

                    string updateQuery = SqlQueryHelper.BuildUpdateQueryWithWhere(
                        safeTable,
                        data,
                        $"[OfflineSqlRowGuid] = {SqlQueryHelper.FormatSqlLiteral(rowGuid)}");

                    var conflict = new Conflict
                    {
                        TableName = tableName,
                        Query = updateQuery,
                        CurrentRowVersion = currentRowVersion,
                        ConflictType = ConflictType.InsertDuplicateKey
                    };

                    AddConflict(rowGuid, conflict);

                    return new Result(ResultType.Conflict, ex.Message, conflict, SqlQueryHelper.DeepCopyRowVersion(currentRowVersion));
                }
                catch (Exception lookupEx)
                {
                    CloseConnection(sqlConnection);
                    return new Result(ResultType.Failed, lookupEx.Message, null, Array.Empty<byte>());
                }
            }
            catch (Exception ex)
            {
                CloseConnection(sqlConnection);
                return new Result(ResultType.Failed, ex.Message, null, Array.Empty<byte>());
            }
        }

        /// <summary>
        /// Updates matching rows in the specified table when <paramref name="currentRowVersion"/> matches the database row version,
        /// recording a <see cref="ConflictType.UpdateRowNotFound"/> or <see cref="ConflictType.UpdateRowVersionMismatch"/> conflict if needed.
        /// </summary>
        /// <param name="tableName">The name of the target table.</param>
        /// <param name="data">A dictionary mapping column names to updated values.</param>
        /// <param name="whereClause">The SQL <c>WHERE</c> predicate identifying the target row.</param>
        /// <param name="currentRowVersion">The expected <c>OfflineSqlRowVersion</c> byte array held by the caller.</param>
        /// <returns>
        /// A <see cref="Result"/> containing the new row version on success, a <see cref="Conflict"/> when the target row is missing
        /// or out of date, or failure details on error.
        /// </returns>
        public Result SafeUpdate(string tableName, Dictionary<string, object> data, string whereClause, byte[] currentRowVersion)
        {
            while (!_canExecuteSafeCommand) ;

            var sqlConnection = new SqlConnection(_connectionString);

            if (data == null || data.Count == 0)
            {
                return new Result(ResultType.Failed, "Update data cannot be empty.", null, Array.Empty<byte>());
            }

            string safeTable = SqlQueryHelper.SanitizeIdentifier(tableName);
            string normalizedWhere = SqlQueryHelper.NormalizeWhereClause(whereClause);

            try
            {
                OpenConnection(sqlConnection);

                // 1) Run a SELECT query with the whereClause and select OfflineSqlRowGuid, OfflineSqlRowVersion
                Guid? existingRowGuid = null;
                byte[]? existingRowVersion = null;

                string selectSql = $"SELECT TOP (1) [OfflineSqlRowGuid], [OfflineSqlRowVersion] FROM {safeTable} WHERE {normalizedWhere};";
                using (var selectCmd = new SqlCommand(selectSql, sqlConnection))
                using (SqlDataReader reader = selectCmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        if (!reader.IsDBNull(0))
                            existingRowGuid = reader.GetGuid(0);

                        if (!reader.IsDBNull(1))
                            existingRowVersion = (byte[])reader[1];
                    }
                }

                // 2) If no rows returned, generate a Guid and add an INSERT statement to the conflict bag (conflict with DELETE)
                if (existingRowGuid is null || existingRowVersion is null)
                {
                    CloseConnection(sqlConnection);

                    Guid conflictKey = SqlQueryHelper.ExtractRowGuidOrNew(data);
                    var insertData = new Dictionary<string, object>(data, StringComparer.OrdinalIgnoreCase);

                    string insertQuery = SqlQueryHelper.BuildInsertQueryFromData(safeTable, insertData);
                    var conflict = new Conflict
                    {
                        TableName = tableName,
                        Query = insertQuery,
                        CurrentRowVersion = Array.Empty<byte>(),
                        ConflictType = ConflictType.UpdateRowNotFound
                    };

                    AddConflict(conflictKey, conflict);

                    return new Result(ResultType.Conflict, "Target row not found for update; recorded as insert conflict.", conflict, Array.Empty<byte>());
                }

                if (SqlQueryHelper.CompareRowVersion(currentRowVersion, existingRowVersion) < 0)
                {
                    CloseConnection(sqlConnection);

                    string conflictUpdateQuery = SqlQueryHelper.BuildUpdateQueryWithWhere(
                        safeTable,
                        data,
                        $"{normalizedWhere} AND [OfflineSqlRowVersion] = {SqlQueryHelper.ToHexLiteral(existingRowVersion)}");

                    var conflict = new Conflict
                    {
                        TableName = tableName,
                        Query = conflictUpdateQuery,
                        CurrentRowVersion = SqlQueryHelper.DeepCopyRowVersion(existingRowVersion),
                        ConflictType = ConflictType.UpdateRowVersionMismatch
                    };

                    AddConflict(existingRowGuid.Value, conflict);

                    return new Result(ResultType.Conflict, "Row version in database is newer than currentRowVersion.", conflict, SqlQueryHelper.DeepCopyRowVersion(existingRowVersion));
                }

                // 3) Execute UPDATE with whereClause and OfflineSqlRowVersion = @rowVersion
                var setClauses = new List<string>();
                var parameterEntries = new List<(string ParamName, object Value)>();
                int idx = 0;

                foreach (var kvp in data)
                {
                    if (kvp.Key.Equals("OfflineSqlRowVersion", StringComparison.OrdinalIgnoreCase))
                        continue;

                    string colName = SqlQueryHelper.SanitizeIdentifier(kvp.Key);
                    string paramName = $"@u{idx++}";
                    setClauses.Add($"{colName} = {paramName}");
                    parameterEntries.Add((paramName, kvp.Value ?? DBNull.Value));
                }

                if (setClauses.Count == 0)
                {
                    CloseConnection(sqlConnection);
                    return new Result(ResultType.Failed, "No updatable columns provided.", null, Array.Empty<byte>());
                }

                string versionParam = "@rowVersion";
                string updateSql =
                    $"UPDATE {safeTable} " +
                    $"SET {string.Join(", ", setClauses)} " +
                    $"OUTPUT INSERTED.[OfflineSqlRowVersion] " +
                    $"WHERE {normalizedWhere} AND [OfflineSqlRowVersion] = {versionParam};";

                byte[] updatedRowVersion = Array.Empty<byte>();
                bool updated = false;

                using (var updateCmd = new SqlCommand(updateSql, sqlConnection))
                {
                    foreach (var (paramName, val) in parameterEntries)
                    {
                        updateCmd.Parameters.AddWithValue(paramName, val);
                    }

                    var rvParam = updateCmd.Parameters.Add(versionParam, SqlDbType.Binary, 8);
                    rvParam.Value = existingRowVersion;

                    using SqlDataReader updateReader = updateCmd.ExecuteReader();
                    if (updateReader.Read())
                    {
                        updated = true;
                        if (!updateReader.IsDBNull(0))
                        {
                            updatedRowVersion = SqlQueryHelper.DeepCopyRowVersion((byte[])updateReader[0]);
                        }
                    }
                }

                CloseConnection(sqlConnection);

                // 4) If step 3 fails due to a version mismatch (no row updated), add the UPDATE statement to the conflict bag
                if (!updated)
                {
                    string conflictUpdateQuery = SqlQueryHelper.BuildUpdateQueryWithWhere(
                        safeTable,
                        data,
                        $"{normalizedWhere} AND [OfflineSqlRowVersion] = {SqlQueryHelper.ToHexLiteral(existingRowVersion)}");

                    Guid conflictKey = existingRowGuid.Value;

                    var conflict = new Conflict
                    {
                        TableName = tableName,
                        Query = conflictUpdateQuery,
                        CurrentRowVersion = SqlQueryHelper.DeepCopyRowVersion(existingRowVersion),
                        ConflictType = ConflictType.UpdateRowVersionMismatch
                    };

                    AddConflict(conflictKey, conflict);

                    return new Result(ResultType.Conflict, "Row version mismatch during update.", conflict, SqlQueryHelper.DeepCopyRowVersion(existingRowVersion));
                }

                return new Result(ResultType.Success, null, null, updatedRowVersion);
            }
            catch (Exception ex)
            {
                CloseConnection(sqlConnection);
                return new Result(ResultType.Failed, ex.Message, null, Array.Empty<byte>());
            }
        }

        /// <summary>
        /// Deletes matching rows from the specified table if the database row version is not newer than <paramref name="currentRowVersion"/>,
        /// recording a conflict if the row was concurrently modified.
        /// </summary>
        /// <param name="tableName">The name of the target table.</param>
        /// <param name="whereClause">The SQL <c>WHERE</c> predicate identifying the target row.</param>
        /// <param name="currentRowVersion">The expected <c>OfflineSqlRowVersion</c> byte array held by the caller.</param>
        /// <returns>
        /// A <see cref="Result"/> indicating success (including when the row is already absent), a <see cref="Conflict"/>
        /// when a newer row version exists in the database, or failure details on error.
        /// </returns>
        public Result SafeDelete(string tableName, string whereClause, byte[] currentRowVersion)
        {
            while (!_canExecuteSafeCommand) ;

            string safeTable = SqlQueryHelper.SanitizeIdentifier(tableName);
            string normalizedWhere = SqlQueryHelper.NormalizeWhereClause(whereClause);

            var sqlConnection = new SqlConnection(_connectionString);

            try
            {
                OpenConnection(sqlConnection);

                // 1) Run a SELECT query with the whereClause and select OfflineSqlRowGuid, OfflineSqlRowVersion
                bool rowExists = false;
                Guid? existingRowGuid = null;
                byte[]? dbRowVersion = null;

                string selectSql = $"SELECT TOP (1) [OfflineSqlRowGuid], [OfflineSqlRowVersion] FROM {safeTable} WHERE {normalizedWhere};";
                using (var selectCmd = new SqlCommand(selectSql, sqlConnection))
                using (SqlDataReader reader = selectCmd.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        rowExists = true;
                        if (!reader.IsDBNull(0))
                            existingRowGuid = reader.GetGuid(0);
                        if (!reader.IsDBNull(1))
                            dbRowVersion = (byte[])reader[1];
                    }
                }

                // 2) If no rows returned, return success indicating it was already done
                if (!rowExists)
                {
                    CloseConnection(sqlConnection);
                    return new Result(ResultType.Success, "Already deleted or row does not exist.", null, Array.Empty<byte>());
                }

                // 3) If currentRowVersion is smaller than the rowVersion in DB then add this as a conflict
                if (dbRowVersion is not null && SqlQueryHelper.CompareRowVersion(currentRowVersion, dbRowVersion) < 0)
                {
                    CloseConnection(sqlConnection);

                    Guid conflictKey = existingRowGuid ?? Guid.NewGuid();
                    string deleteQuery = $"DELETE FROM {safeTable} WHERE {normalizedWhere};";

                    var conflict = new Conflict
                    {
                        TableName = tableName,
                        Query = deleteQuery,
                        CurrentRowVersion = dbRowVersion,
                        ConflictType = ConflictType.UpdateRowVersionMismatch
                    };

                    AddConflict(conflictKey, conflict);

                    return new Result(ResultType.Conflict, "Row version in database is newer than currentRowVersion.", conflict, Array.Empty<byte>());
                }

                // 4) Delete matching rows and return success
                string deleteSql = $"DELETE FROM {safeTable} WHERE {normalizedWhere};";
                using (var deleteCmd = new SqlCommand(deleteSql, sqlConnection))
                {
                    deleteCmd.ExecuteNonQuery();
                }

                CloseConnection(sqlConnection);
                return new Result();
            }
            catch (Exception ex)
            {
                CloseConnection(sqlConnection);
                return new Result(ResultType.Failed, ex.Message, null, Array.Empty<byte>());
            }
        }

        /// <summary>
        /// Executes the configured <see cref="IResolutionStrategy"/> to resolve accumulated synchronization conflicts.
        /// </summary>
        /// <returns>
        /// A <see cref="Result"/> describing the conflict resolution outcome, or a failure result if resolution is already in progress.
        /// </returns>
        public Result ResolveConflicts()
        {
            if (!_canExecuteSafeCommand)
            {
                return new Result(ResultType.Failed, "Cannot resolve conflicts while another procedure call is resolving conflicts", null, null!);
            }

            return _resolutionStrategy.Resolve(ref _conflicts, ref _canExecuteSafeCommand, _connectionString);
        }

        /// <summary>
        /// Executes a raw SQL non-query statement directly without optimistic concurrency checks or conflict tracking.
        /// </summary>
        /// <param name="query">The SQL statement to execute.</param>
        public void ExecuteUnsafeNonQuery(string query)
        {
            var sqlConnection = new SqlConnection(_connectionString);

            OpenConnection(sqlConnection);
            using (SqlCommand command = new SqlCommand(query, sqlConnection))
            {
                command.ExecuteNonQuery();
            }
            CloseConnection(sqlConnection);
        }

        /// <summary>
        /// Executes a raw SQL query directly and passes the resulting <see cref="DbDataReader"/> to <paramref name="handleResult"/>.
        /// </summary>
        /// <param name="query">The SQL query to execute.</param>
        /// <param name="handleResult">Callback invoked with the open <see cref="DbDataReader"/> to read query results.</param>
        public void ExecuteUnsafeQuery(string query, Action<DbDataReader> handleResult)
        {
            var sqlConnection = new SqlConnection(_connectionString);

            OpenConnection(sqlConnection);
            using (SqlCommand command = new SqlCommand(query, sqlConnection))
            {
                using (DbDataReader reader = command.ExecuteReader())
                {
                    handleResult(reader);
                }
            }
            CloseConnection(sqlConnection);
        }

        /// <summary>
        /// Executes a sequence of raw SQL statements within a single transaction, rolling back on error.
        /// </summary>
        /// <param name="queries">The ordered list of SQL statements to run inside the transaction.</param>
        public void ExecuteUnsafeTransaction(List<string> queries)
        {
            var sqlConnection = new SqlConnection(_connectionString);

            OpenConnection(sqlConnection);
            using (SqlTransaction transaction = sqlConnection.BeginTransaction())
            {
                try
                {
                    foreach (var query in queries)
                    {
                        using (SqlCommand command = new SqlCommand(query, sqlConnection, transaction))
                        {
                            command.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
            CloseConnection(sqlConnection);
        }

        /// <summary>
        /// Clears recorded conflicts and suppresses finalization for this instance.
        /// </summary>
        public void Dispose()
        {
            _conflicts.Clear();
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Finalizer that clears recorded conflicts when garbage-collected without explicit disposal.
        /// </summary>
        ~OfflineSql()
        {
            _conflicts.Clear();
        }

        /// <summary>
        /// Opens <paramref name="sqlConnection"/> if it is not already in <see cref="ConnectionState.Open"/>.
        /// </summary>
        /// <param name="sqlConnection">The <see cref="SqlConnection"/> to open.</param>
        private void OpenConnection(SqlConnection sqlConnection)
        {
            if (sqlConnection.State != ConnectionState.Open)
            {
                sqlConnection.Open();
            }
        }

        /// <summary>
        /// Closes <paramref name="sqlConnection"/> if it is not already in <see cref="ConnectionState.Closed"/>.
        /// </summary>
        /// <param name="sqlConnection">The <see cref="SqlConnection"/> to close.</param>
        private void CloseConnection(SqlConnection sqlConnection)
        {
            if (sqlConnection.State != ConnectionState.Closed)
            {
                sqlConnection.Close();
            }
        }

        /// <summary>
        /// Appends a <see cref="Conflict"/> to the bag associated with <paramref name="rowGuid"/>.
        /// </summary>
        /// <param name="rowGuid">The entity identifier used as the conflict dictionary key.</param>
        /// <param name="conflict">The conflict instance to record.</param>
        private void AddConflict(Guid rowGuid, Conflict conflict)
        {
            var queue = _conflicts.GetOrAdd(rowGuid, _ => new ConcurrentBag<Conflict>());
            queue.Add(conflict);
        }

        /// <summary>
        /// Verifies that every user table in the database contains both <c>OfflineSqlRowVersion</c> (<c>timestamp</c>)
        /// and <c>OfflineSqlRowGuid</c> (<c>uniqueidentifier</c>) columns.
        /// </summary>
        private void TableStructureCheck()
        {
            string query = @"DECLARE  @neededCols INT, @tableCount INT, @validTableStructure bit;

                            SELECT @neededCols = count (*) 
                            FROM sys.tables t
                            JOIN sys.columns c ON t.object_id = c.object_id
                            JOIN sys.types ty ON c.user_type_id = ty.user_type_id
                            where (c.name = 'OfflineSqlRowVersion' and ty.name = 'timestamp') or (c.name = 'OfflineSqlRowGuid' and ty.name = 'uniqueidentifier')

                            select @tableCount = count (*)
                            FROM sys.tables;

                            SET @validTableStructure =
                                CASE
                                    WHEN @neededCols = 2 * @tableCount THEN 1
                                    ELSE 0
                                END;

                            select @validTableStructure";

            //it is ok to use the unsafe version as this query doesn't have side effects
            ExecuteUnsafeQuery(query, reader =>
            {
                if (!reader.Read() || !reader.GetBoolean(0))
                    throw new Exception("Invalid database table structure [each table has to have (OfflineSqlRowVersion rowversion, OfflineSqlRowGuid UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID())]");
            });


        }

        /// <summary>
        /// Retrieves the ordered column names of the primary key or highest-priority active unique index for <paramref name="safeTable"/>.
        /// </summary>
        /// <param name="safeTable">The sanitized table identifier (optionally schema-qualified).</param>
        /// <returns>A list of key column names in ordinal order.</returns>
        private List<string> GetPrimaryOrUniqueKeyColumns(string safeTable)
        {
            var sqlConnection = new SqlConnection(_connectionString);

            // Unbracket object name for OBJECT_ID lookup while preserving schema if provided
            string unbracketed = safeTable.Trim('[', ']');
            string[] parts = unbracketed.Split("].[", StringSplitOptions.RemoveEmptyEntries);
            string objectTarget = parts.Length == 2
                ? $"[{parts[0].Trim('[', ']')}].[{parts[1].Trim('[', ']')}]"
                : $"[dbo].[{parts[0].Trim('[', ']')}]";

            string sql = @"
                ;WITH RankedIndexes AS (
                    SELECT
                        i.index_id,
                        i.is_primary_key,
                        DENSE_RANK() OVER (
                            ORDER BY
                                CASE WHEN i.is_primary_key = 1 THEN 0 ELSE 1 END,
                                i.index_id
                        ) AS priority_rank
                    FROM sys.indexes i
                    WHERE i.object_id = OBJECT_ID(@objName)
                      AND (i.is_primary_key = 1 OR i.is_unique = 1)
                      AND i.is_disabled = 0
                )
                SELECT c.name
                FROM RankedIndexes r
                JOIN sys.index_columns ic
                  ON ic.object_id = OBJECT_ID(@objName) AND ic.index_id = r.index_id
                JOIN sys.columns c
                  ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE r.priority_rank = 1
                  AND ic.is_included_column = 0
                ORDER BY ic.key_ordinal;";

            OpenConnection(sqlConnection);

            var keyCols = new List<string>();
            using var cmd = new SqlCommand(sql, sqlConnection);
            cmd.Parameters.AddWithValue("@objName", objectTarget);

            using SqlDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                    keyCols.Add(reader.GetString(0));
            }

            CloseConnection(sqlConnection);
            return keyCols;
        }

    }
}