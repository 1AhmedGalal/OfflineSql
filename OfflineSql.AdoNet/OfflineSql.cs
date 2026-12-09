using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.ConflictResolution;
using OfflineSql.AdoNet.SqlResult;
using System.Collections.Concurrent;
using System.Data.Common;

namespace OfflineSql.AdoNet
{
    public class OfflineSql : IDisposable
    {
        private SqlConnection _sqlConnection;
        private ResolutionStrategyType _conflictResolutionStrategyType;
        private ConcurrentDictionary<Guid, ConcurrentQueue<Conflict>> _conflicts;
        
        public OfflineSql(string connectionString, ResolutionStrategyType conflictResolutionStrategyType)
        {
            _sqlConnection = new SqlConnection(connectionString);
            TableStructureCheck();

            _conflictResolutionStrategyType = conflictResolutionStrategyType;
            _conflicts = new ConcurrentDictionary<Guid, ConcurrentQueue<Conflict>>();
        }

        public Result SafeInsert(string tableName, Dictionary<string, object> data)
        {
            //1) Try to insert the data into table

            //2) If insertion fails due to a conflict, add this query to the conflict bag but turn the query into an update query 
            
            return new Result();
        }

        public Result SafeUpdate(string tableName, Dictionary<string, object> data, string whereClause, Guid CurrentRowGuid)
        {
            //1) Run a select query with the whereClause and select the OfflineSqlRowGuid, OfflineSqlRowVersion

            //2) If the select query returns no rows, then make a Guid and add this to the conflict bag but as an insert statement [this is a conflict with a delete operation]

            //3) Else exec. the query of the update with the whereClause and add to condition that OfflineSqlRowVersion = CurrentRowVersion

            //4) If step 3 fails due to a conflict then add the update statement to the conflict bag

            return new Result();
        }

        public Result SafeDelete(string tableName, string whereClause)
        {
            //1) Run a select query with the whereClause and select the OfflineSqlRowGuid, OfflineSqlRowVersion

            //2) If the select query returns no rows, then return success but with an indicator that this was already done

            //3) Else return success
            
            return new Result();
        }

        public void ExecuteUnsafeNonQuery(string query)
        {
            OpenConnection();
            using (SqlCommand command = new SqlCommand(query, _sqlConnection))
            {
                command.ExecuteNonQuery();
            }
            CloseConnection();
        }

        public void ExecuteUnsafeQuery(string query, Action<DbDataReader> handleResult)
        {
            OpenConnection();
            using (SqlCommand command = new SqlCommand(query, _sqlConnection))
            {
                using (DbDataReader reader = command.ExecuteReader())
                {
                    handleResult(reader);
                }
            }
            CloseConnection();
        }

        public void ExecuteUnsafeTransaction(List<string> queries)
        {
            OpenConnection();
            using (SqlTransaction transaction = _sqlConnection.BeginTransaction())
            {
                try
                {
                    foreach (var query in queries)
                    {
                        using (SqlCommand command = new SqlCommand(query, _sqlConnection, transaction))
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
            CloseConnection();
        }

        public void Dispose()
        {
            _sqlConnection.Dispose();
            GC.SuppressFinalize(this);
        }

        ~OfflineSql() 
        {
            _sqlConnection.Dispose();
        }

        private void OpenConnection()
        {
            if (_sqlConnection.State != System.Data.ConnectionState.Open)
            {
                _sqlConnection.Open();
            }
        }

        private void CloseConnection()
        {
            if (_sqlConnection.State != System.Data.ConnectionState.Closed)
            {
                _sqlConnection.Close();
            }
        }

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

    }
}