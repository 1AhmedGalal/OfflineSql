using OfflineSql.AdoNet.IntegrationTests.Infrastructure;

namespace OfflineSql.AdoNet.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class SafeUpdateTests : SafeMethodTestBase
{
    public SafeUpdateTests(SqlServerFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public void SafeUpdate_MatchingRowVersion_PersistsChangeAndReturnsNewerVersion()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 20, "before");

        var updated = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "after" },
            "id = 20",
            inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Success, updated.ResultType);
        Assert.Null(updated.ErrorMessage);
        Assert.Null(updated.Conflict);
        Assert.Equal(8, updated.CurrentRowVersion.Length);
        AssertNewerVersion(updated.CurrentRowVersion, inserted.CurrentRowVersion);
        Assert.False(sut.ConflictsExist);

        UserRow row = Assert.IsType<UserRow>(UserStore.Find(ConnectionString, 20));
        Assert.Equal("after", row.Name);
        AssertSameVersion(updated.CurrentRowVersion, row.RowVersion);
    }

    [Fact]
    public void SafeUpdate_WhereKeywordPrefix_UpdatesOnlyTheMatchingRow()
    {
        using var sut = CreateClient();
        var first = Insert(sut, 21, "first");
        Insert(sut, 22, "second");

        var updated = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "first-updated" },
            "WHERE id = 21",
            first.CurrentRowVersion);

        Assert.Equal(ResultType.Success, updated.ResultType);
        Assert.Equal("first-updated", UserStore.Find(ConnectionString, 21)?.Name);
        Assert.Equal("second", UserStore.Find(ConnectionString, 22)?.Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SafeUpdate_NullOrEmptyData_ReturnsFailed(bool useNull)
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 23, "kept");
        Dictionary<string, object> data = useNull ? null! : new Dictionary<string, object>();

        var result = sut.SafeUpdate("User", data, "id = 23", inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Failed, result.ResultType);
        Assert.Equal("Update data cannot be empty.", result.ErrorMessage);
        Assert.Null(result.Conflict);
        Assert.False(sut.ConflictsExist);
        Assert.Equal("kept", UserStore.Find(ConnectionString, 23)?.Name);
        AssertSameVersion(inserted.CurrentRowVersion, UserStore.Find(ConnectionString, 23)!.RowVersion);
    }

    [Fact]
    public void SafeUpdate_MissingRow_RecordsInsertConflict()
    {
        using var sut = CreateClient();
        var data = new Dictionary<string, object>
        {
            ["id"] = 24,
            ["name"] = "restored"
        };

        var result = sut.SafeUpdate("User", data, "id = 24", Array.Empty<byte>());

        Assert.Equal(ResultType.Conflict, result.ResultType);
        Assert.Equal("Target row not found for update; recorded as insert conflict.", result.ErrorMessage);
        Assert.NotNull(result.Conflict);
        Assert.Equal(ConflictType.UpdateRowNotFound, result.Conflict.ConflictType);
        Assert.Equal("User", result.Conflict.TableName);
        Assert.Contains("INSERT", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("restored", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(result.CurrentRowVersion);
        Assert.True(sut.ConflictsExist);
        Assert.Null(UserStore.Find(ConnectionString, 24));
    }

    [Fact]
    public void SafeUpdate_MissingRow_ResolveConflictsInsertsTheRow()
    {
        using var sut = CreateClient();
        var conflicted = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["id"] = 25, ["name"] = "inserted-by-resolve" },
            "id = 25",
            Array.Empty<byte>());
        Assert.Equal(ResultType.Conflict, conflicted.ResultType);

        var resolved = sut.ResolveConflicts();

        Assert.Equal(ResultType.Success, resolved.ResultType);
        Assert.False(sut.ConflictsExist);
        Assert.Equal("inserted-by-resolve", UserStore.Find(ConnectionString, 25)?.Name);
    }

    [Fact]
    public void SafeUpdate_StaleRowVersion_RecordsVersionMismatchAndLeavesRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 26, "original");
        UserStore.SetName(ConnectionString, 26, "server-write");
        UserRow current = UserStore.Find(ConnectionString, 26)!;

        var result = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "client-write" },
            "id = 26",
            inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Conflict, result.ResultType);
        Assert.Equal("Row version in database is newer than currentRowVersion.", result.ErrorMessage);
        Assert.NotNull(result.Conflict);
        Assert.Equal(ConflictType.UpdateRowVersionMismatch, result.Conflict.ConflictType);
        Assert.Contains("UPDATE", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("client-write", result.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        AssertSameVersion(current.RowVersion, result.CurrentRowVersion);
        AssertSameVersion(current.RowVersion, result.Conflict.CurrentRowVersion);
        Assert.True(sut.ConflictsExist);

        UserRow row = UserStore.Find(ConnectionString, 26)!;
        Assert.Equal("server-write", row.Name);
        AssertSameVersion(current.RowVersion, row.RowVersion);
    }

    [Fact]
    public void SafeUpdate_StaleRowVersion_ResolveConflictsAppliesUpdate()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 27, "original");
        UserStore.SetName(ConnectionString, 27, "server-write");
        var conflicted = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "client-write" },
            "id = 27",
            inserted.CurrentRowVersion);
        Assert.Equal(ResultType.Conflict, conflicted.ResultType);

        var resolved = sut.ResolveConflicts();

        Assert.Equal(ResultType.Success, resolved.ResultType);
        Assert.False(sut.ConflictsExist);
        UserRow row = UserStore.Find(ConnectionString, 27)!;
        Assert.Equal("client-write", row.Name);
        AssertNewerVersion(row.RowVersion, conflicted.CurrentRowVersion);
    }

    [Fact]
    public void SafeUpdate_EmptyWhere_ThrowsAndLeavesRow()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 28, "kept");

        var exception = Assert.Throws<ArgumentException>(() => sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "changed" },
            "   ",
            inserted.CurrentRowVersion));

        Assert.Equal("whereClause", exception.ParamName);
        Assert.False(sut.ConflictsExist);
        Assert.Equal("kept", UserStore.Find(ConnectionString, 28)?.Name);
    }

    [Fact]
    public void SafeUpdate_OnlyRowVersionColumn_ReturnsFailed()
    {
        using var sut = CreateClient();
        var inserted = Insert(sut, 29, "kept");

        var result = sut.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["OfflineSqlRowVersion"] = inserted.CurrentRowVersion },
            "id = 29",
            inserted.CurrentRowVersion);

        Assert.Equal(ResultType.Failed, result.ResultType);
        Assert.Equal("No updatable columns provided.", result.ErrorMessage);
        Assert.False(sut.ConflictsExist);
        Assert.Equal("kept", UserStore.Find(ConnectionString, 29)?.Name);
        AssertSameVersion(inserted.CurrentRowVersion, UserStore.Find(ConnectionString, 29)!.RowVersion);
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
