using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.SqlResult;
using System.Data.Common;

namespace OfflineSql.AdoNet
{
    public class OfflineSql : IDisposable
    {
        private string _connectionString;
        private SqlConnection _sqlConnection;

        public OfflineSql(string connectionString)
        {
            _connectionString = connectionString;
            _sqlConnection = new SqlConnection(_connectionString);
            TableStructureCheck();
        }

        public Result SafeInsert(string tableName, Dictionary<string, object> data)
        {
            return new Result();
        }

        public Result SafeUpdate(string tableName, Dictionary<string, object> data, string whereClause)
        {
            return new Result();
        }

        public Result SafeDelete(string tableName, string whereClause)
        {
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