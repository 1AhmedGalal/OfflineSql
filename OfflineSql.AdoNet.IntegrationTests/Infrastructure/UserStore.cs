using Microsoft.Data.SqlClient;

namespace OfflineSql.AdoNet.IntegrationTests.Infrastructure;

internal sealed record UserRow(int Id, string? Name, byte[] RowVersion, Guid RowGuid);

internal static class UserStore
{
    public static void DeleteAll(string connectionString)
    {
        using var connection = Open(connectionString);
        using var command = new SqlCommand("DELETE FROM [dbo].[User];", connection);
        command.ExecuteNonQuery();
    }

    public static int Count(string connectionString)
    {
        using var connection = Open(connectionString);
        using var command = new SqlCommand("SELECT COUNT(*) FROM [dbo].[User];", connection);
        return (int)command.ExecuteScalar()!;
    }

    public static UserRow? Find(string connectionString, int id)
    {
        using var connection = Open(connectionString);
        using var command = new SqlCommand(
            """
            SELECT [id], [name], [OfflineSqlRowVersion], [OfflineSqlRowGuid]
            FROM [dbo].[User]
            WHERE [id] = @id;
            """,
            connection);
        command.Parameters.AddWithValue("@id", id);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return null;

        byte[] version = (byte[])reader[2];
        byte[] copy = new byte[version.Length];
        Buffer.BlockCopy(version, 0, copy, 0, version.Length);

        return new UserRow(
            reader.GetInt32(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            copy,
            reader.GetGuid(3));
    }

    public static void SetName(string connectionString, int id, string name)
    {
        using var connection = Open(connectionString);
        using var command = new SqlCommand(
            "UPDATE [dbo].[User] SET [name] = @name WHERE [id] = @id;",
            connection);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@id", id);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException($"Expected to update one User row with id {id}.");
    }

    private static SqlConnection Open(string connectionString)
    {
        var connection = new SqlConnection(connectionString);
        connection.Open();
        return connection;
    }
}
