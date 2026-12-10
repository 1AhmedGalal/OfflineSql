namespace OfflineSql.AdoNet.IntegrationTests.Infrastructure;

public abstract class SafeMethodTestBase
{
    private readonly SqlServerFixture _fixture;

    protected SafeMethodTestBase(SqlServerFixture fixture)
    {
        _fixture = fixture;
        UserStore.DeleteAll(fixture.ConnectionString);
    }

    protected string ConnectionString => _fixture.ConnectionString;

    protected OfflineSqlClient CreateClient() => new(ConnectionString);

    protected static void AssertSameVersion(byte[] expected, byte[] actual)
    {
        Assert.Equal(Convert.ToHexString(expected), Convert.ToHexString(actual));
    }

    protected static void AssertNewerVersion(byte[] newer, byte[] older)
    {
        Assert.True(Compare(newer, older) > 0, "Expected the new row version to be greater than the previous one.");
    }

    private static int Compare(byte[] left, byte[] right)
    {
        int length = Math.Min(left.Length, right.Length);
        for (int i = 0; i < length; i++)
        {
            int cmp = left[i].CompareTo(right[i]);
            if (cmp != 0)
                return cmp;
        }

        return left.Length.CompareTo(right.Length);
    }
}
