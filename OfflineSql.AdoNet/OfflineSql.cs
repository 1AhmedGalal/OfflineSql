using Microsoft.Data.SqlClient;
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

        public Result UnsafeQuery(string query)
        {
            return new Result();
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
         
    }
}