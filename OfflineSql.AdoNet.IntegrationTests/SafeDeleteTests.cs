using OfflineSql.AdoNet.IntegrationTests.Infrastructure;

namespace OfflineSql.AdoNet.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class SafeDeleteTests : SafeMethodTestBase
{
    public SafeDeleteTests(SqlServerFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public void SafeDelete_MatchingRowVersion_RemovesOnlyTheMatchingRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 30, "gone");
        Insert(sut, 31, "kept");

        var deleted = sut.SafeDelete("User", "id = 30", inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Success, deleted.ResultType);
        Assert.Null(deleted.ErrorMessage);
        Assert.Null(deleted.Conflict);
        Assert.False(sut.ConflictsExist);
        Assert.Null(UserStore.Find(ConnectionString, 30));
        Assert.Equal("kept", UserStore.Find(ConnectionString, 31)?.Name);
    }

    [Fact]
    public void SafeDelete_WhereKeywordPrefix_RemovesRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 32, "gone");

        var deleted = sut.SafeDelete("User", "WHERE id = 32", inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Success, deleted.ResultType);
        Assert.Null(UserStore.Find(ConnectionString, 32));
    }

    [Fact]
    public void SafeDelete_MissingRow_ReturnsSuccessWithoutConflict()
    {
        using var sut = CreateClient();

        var deleted = sut.SafeDelete("User", "id = 33", Array.Empty<byte>());

        Assert.Equal(ResultType.Success, deleted.ResultType);
        Assert.Equal("Already deleted or row does not exist.", deleted.ErrorMessage);
        Assert.Null(deleted.Conflict);
        Assert.Empty(deleted.CurrentRowVersion);
        Assert.False(sut.ConflictsExist);
    }

    [Fact]
    public void SafeDelete_RepeatedDelete_ReturnsSuccess()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 34, "gone");

        var first = sut.SafeDelete("User", "id = 34", inserted.CurrentRowVersion);
        var second = sut.SafeDelete("User", "id = 34", inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Success, first.ResultType);
        Assert.Equal(ResultType.Success, second.ResultType);
        Assert.Equal("Already deleted or row does not exist.", second.ErrorMessage);
        Assert.False(sut.ConflictsExist);
        Assert.Null(UserStore.Find(ConnectionString, 34));
    }

    [Fact]
    public void SafeDelete_StaleRowVersion_RecordsConflictAndKeepsRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 35, "original");
        UserStore.SetName(ConnectionString, 35, "server-write");
        UserRow current = UserStore.Find(ConnectionString, 35)!;

        var result = sut.SafeDelete("User", "id = 35", inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Conflict, result.ResultType);
        Assert.Equal("Row version in database is newer than currentRowVersion.", result.ErrorMessage);
        Assert.NotNull(result.Conflict);
        Assert.Equal(ConflictType.UpdateRowVersionMismatch, result.Conflict.ConflictType);
        Assert.Equal("User", result.Conflict.TableName);
        Assert.Contains("DELETE", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("id = 35", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        AssertSameVersion(current.RowVersion, result.Conflict.CurrentRowVersion);
        Assert.Empty(result.CurrentRowVersion);
        Assert.True(sut.ConflictsExist);

        UserRow row = UserStore.Find(ConnectionString, 35)!;
        Assert.Equal("server-write", row.Name);
        AssertSameVersion(current.RowVersion, row.RowVersion);
    }

    [Fact]
    public void SafeDelete_StaleRowVersion_ResolveConflictsDeletesTheRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 36, "original");
        UserStore.SetName(ConnectionString, 36, "server-write");
        var conflicted = sut.SafeDelete("User", "id = 36", inserted.CurrentRowVersion);
        Assert.Equal(ResultType.Conflict, conflicted.ResultType);

        var resolved = sut.ResolveConflicts();

        Assert.Equal(ResultType.Success, resolved.ResultType);
        Assert.False(sut.ConflictsExist);
        Assert.Null(UserStore.Find(ConnectionString, 36));
    }

    [Fact]
    public void SafeDelete_EmptyWhere_ThrowsAndLeavesRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 37, "kept");

        var exception = Assert.Throws<ArgumentException>(() =>
            sut.SafeDelete("User", "   ", inserted.CurrentRowVersion));

        Assert.Equal("whereClause", exception.ParamName);
        Assert.False(sut.ConflictsExist);
        Assert.Equal("kept", UserStore.Find(ConnectionString, 37)?.Name);
    }

    [Fact]
    public void SafeDelete_UnknownTable_ReturnsFailed()
    {
        using var sut = CreateClient();

        var result = sut.SafeDelete("MissingTable", "id = 1", Array.Empty<byte>());

        Assert.Equal(ResultType.Failed, result.ResultType);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        Assert.False(sut.ConflictsExist);
    }

    private Result Insert(OfflineSqlClient sut, int id, string name)
    {
        var result = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = id,
            ["name"] = name
        });
        Assert.Equal(ResultType.Success, result.ResultType);
        return result;
    }
}
