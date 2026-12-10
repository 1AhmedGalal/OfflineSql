using Microsoft.Data.SqlClient;

namespace OfflineSql.AdoNet.IntegrationTests.Infrastructure;

/// <summary>
/// Creates the <c>OfflineSql_SafeMethodTests</c> database on SQL Server Express and a single
/// <c>User</c> table that satisfies the offline row-version schema.
/// Override the instance with the <c>OFFLINESQL_TEST_SERVER</c> environment variable.
/// </summary>
public sealed class SqlServerFixture
{
    public const string DatabaseName = "OfflineSql_SafeMethodTests";

    public string ConnectionString { get; }

    public SqlServerFixture()
    {
        string? server = Environment.GetEnvironmentVariable("OFFLINESQL_TEST_SERVER");
        if (string.IsNullOrWhiteSpace(server))
            server = @"localhost\SQLEXPRESS";

        var builder = new SqlConnectionStringBuilder
        {
            DataSource = server,
            InitialCatalog = "master",
            IntegratedSecurity = true,
            TrustServerCertificate = true
        };

        using (var master = new SqlConnection(builder.ConnectionString))
        {
            master.Open();
            using var createDb = master.CreateCommand();
            createDb.CommandText = $"""
                IF DB_ID(N'{DatabaseName}') IS NULL
                    CREATE DATABASE [{DatabaseName}];
                """;
            createDb.ExecuteNonQuery();
        }

        builder.InitialCatalog = DatabaseName;
        ConnectionString = builder.ConnectionString;

        using var database = new SqlConnection(ConnectionString);
        database.Open();
        using var setup = database.CreateCommand();
        setup.CommandText = """
            DECLARE @drop nvarchar(max) = N'';
            SELECT @drop += N'DROP TABLE ' + QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name) + N';'
            FROM sys.tables;
            EXEC sp_executesql @drop;

            CREATE TABLE [dbo].[User]
            (
                [id] int NOT NULL CONSTRAINT [PK_User] PRIMARY KEY,
                [name] varchar(100) NULL,
                [OfflineSqlRowVersion] rowversion NOT NULL,
                [OfflineSqlRowGuid] uniqueidentifier NOT NULL CONSTRAINT [DF_User_OfflineSqlRowGuid] DEFAULT NEWID()
            );
            """;
        setup.ExecuteNonQuery();
    }
}
