using OfflineSql.AdoNet.IntegrationTests.Infrastructure;

namespace OfflineSql.AdoNet.IntegrationTests;

[Collection(SqlServerCollection.Name)]
public class SafeInsertTests : SafeMethodTestBase
{
    public SafeInsertTests(SqlServerFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public void SafeInsert_NewRow_PersistsRowAndReturnsRowVersion()
    {
        using var sut = CreateClient();

        var result = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 1,
            ["name"] = "ahmed"
        });

        Assert.Equal(ResultType.Success, result.ResultType);
        Assert.Null(result.ErrorMessage);
        Assert.Null(result.Conflict);
        Assert.Equal(8, result.CurrentRowVersion.Length);
        Assert.False(sut.ConflictsExist);

        UserRow row = Assert.IsType<UserRow>(UserStore.Find(ConnectionString, 1));
        Assert.Equal("ahmed", row.Name);
        Assert.NotEqual(Guid.Empty, row.RowGuid);
        AssertSameVersion(row.RowVersion, result.CurrentRowVersion);
        Assert.Equal(1, UserStore.Count(ConnectionString));
    }

    [Fact]
    public void SafeInsert_BracketedTableName_PersistsRow()
    {
        using var sut = CreateClient();

        var result = sut.SafeInsert("[User]", new Dictionary<string, object>
        {
            ["id"] = 2,
            ["name"] = "galal"
        });

        Assert.Equal(ResultType.Success, result.ResultType);
        Assert.Equal("galal", UserStore.Find(ConnectionString, 2)?.Name);
    }

    [Fact]
    public void SafeInsert_NullName_StoresDatabaseNull()
    {
        using var sut = CreateClient();

        var result = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 3,
            ["name"] = null!
        });

        Assert.Equal(ResultType.Success, result.ResultType);
        Assert.Null(UserStore.Find(ConnectionString, 3)?.Name);
    }

    [Fact]
    public void SafeInsert_NameContainingQuote_IsStoredAsData()
    {
        using var sut = CreateClient();
        const string name = "O'Brien'); DROP TABLE [User];--";

        var result = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 4,
            ["name"] = name
        });

        Assert.Equal(ResultType.Success, result.ResultType);
        Assert.Equal(name, UserStore.Find(ConnectionString, 4)?.Name);
        Assert.Equal(1, UserStore.Count(ConnectionString));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SafeInsert_NullOrEmptyData_ReturnsFailed(bool useNull)
    {
        using var sut = CreateClient();
        Dictionary<string, object> data = useNull ? null! : new Dictionary<string, object>();

        var result = sut.SafeInsert("User", data);

        Assert.Equal(ResultType.Failed, result.ResultType);
        Assert.Equal("Insert data cannot be empty.", result.ErrorMessage);
        Assert.Null(result.Conflict);
        Assert.Empty(result.CurrentRowVersion);
        Assert.False(sut.ConflictsExist);
        Assert.Equal(0, UserStore.Count(ConnectionString));
    }

    [Fact]
    public void SafeInsert_UnknownTable_ReturnsFailed()
    {
        using var sut = CreateClient();

        var result = sut.SafeInsert("MissingTable", new Dictionary<string, object>
        {
            ["id"] = 1,
            ["name"] = "ahmed"
        });

        Assert.Equal(ResultType.Failed, result.ResultType);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
        Assert.Null(result.Conflict);
        Assert.False(sut.ConflictsExist);
    }

    [Fact]
    public void SafeInsert_DuplicatePrimaryKey_RecordsInsertConflictAndLeavesOriginalRow()
    {
        using var sut = CreateClient();
        var inserted = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 10,
            ["name"] = "original"
        });
        Assert.Equal(ResultType.Success, inserted.ResultType);

        var conflicted = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 10,
            ["name"] = "duplicate"
        });

        Assert.Equal(ResultType.Conflict, conflicted.ResultType);
        Assert.NotNull(conflicted.Conflict);
        Assert.Equal(ConflictType.InsertDuplicateKey, conflicted.Conflict.ConflictType);
        Assert.Equal("User", conflicted.Conflict.TableName);
        Assert.Contains("UPDATE", conflicted.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[name]", conflicted.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("duplicate", conflicted.Conflict.Query, StringComparison.OrdinalIgnoreCase);
        AssertSameVersion(inserted.CurrentRowVersion, conflicted.CurrentRowVersion);
        AssertSameVersion(inserted.CurrentRowVersion, conflicted.Conflict.CurrentRowVersion);
        Assert.True(sut.ConflictsExist);
        Assert.Single(sut.Conflicts);
        Assert.Single(sut.Conflicts.Single().Value);

        UserRow row = Assert.IsType<UserRow>(UserStore.Find(ConnectionString, 10));
        Assert.Equal("original", row.Name);
        AssertSameVersion(inserted.CurrentRowVersion, row.RowVersion);
        Assert.Equal(1, UserStore.Count(ConnectionString));
    }

    [Fact]
    public void SafeInsert_DuplicatePrimaryKey_ResolveConflictsAppliesPendingUpdate()
    {
        using var sut = CreateClient();
        sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 11,
            ["name"] = "original"
        });
        var conflicted = sut.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = 11,
            ["name"] = "resolved"
        });
        Assert.Equal(ResultType.Conflict, conflicted.ResultType);

        var resolved = sut.ResolveConflicts();

        Assert.Equal(ResultType.Success, resolved.ResultType);
        Assert.False(sut.ConflictsExist);
        UserRow row = Assert.IsType<UserRow>(UserStore.Find(ConnectionString, 11));
        Assert.Equal("resolved", row.Name);
        AssertNewerVersion(row.RowVersion, conflicted.CurrentRowVersion);
    }
}
