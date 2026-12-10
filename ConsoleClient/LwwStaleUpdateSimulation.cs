using System.Runtime.InteropServices;
using System.Text;
using OfflineSql.AdoNet.SqlResult;
using OfflineDatabase = OfflineSql.AdoNet.SqlExecuter.OfflineSql;

/// <summary>
/// Plays an insert followed by a stale update: client A commits, client B still holds the
/// previous row version, the server records a conflict, and client B resolves it with last-writer-wins.
/// </summary>
internal static class LwwStaleUpdateSimulation
{
    private const int UserId = 88001;
    private const string ClientBName = "Sam (offline last writer)";

    public static void Run(string connectionString)
    {
        ConsoleUi.Prepare();
        ConsoleUi.Banner();
        ConsoleUi.Cast();

        using var server = new OfflineDatabase(connectionString);
        using var clientA = new OfflineDatabase(connectionString);
        using var clientB = new OfflineDatabase(connectionString);

        server.ExecuteUnsafeNonQuery($"DELETE FROM [User] WHERE id = {UserId};");
        ConsoleUi.Say("SERVER", ConsoleUi.Server, $"Cleared User {UserId} so this run starts from an empty row.");
        Console.WriteLine();

        ConsoleUi.Scene(1, "INSERT");
        var inserted = clientA.SafeInsert("User", new Dictionary<string, object>
        {
            ["id"] = UserId,
            ["name"] = "Nora"
        });
        if (inserted.ResultType != ResultType.Success)
        {
            ConsoleUi.Fail("CLIENT A", $"Insert failed: {inserted.ErrorMessage}");
            return;
        }

        byte[] versionAfterInsert = inserted.CurrentRowVersion.ToArray();
        byte[] clientBSnapshot = versionAfterInsert.ToArray();

        ConsoleUi.Say("CLIENT A", ConsoleUi.ClientA, $"Inserted User {UserId}   name = \"Nora\"");
        ConsoleUi.Say("SERVER", ConsoleUi.Server, $"Accepted the insert.   row version {Hex(versionAfterInsert)}");
        ConsoleUi.Say("CLIENT B", ConsoleUi.ClientB, $"Synced that snapshot.   local version {Hex(clientBSnapshot)}");
        PrintRow(server);
        ConsoleUi.Beat();

        ConsoleUi.Scene(2, "CLIENT A UPDATES WITH A FRESH VERSION");
        var clientAUpdate = clientA.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = "Nora (edited on server)" },
            $"id = {UserId}",
            versionAfterInsert);
        if (clientAUpdate.ResultType != ResultType.Success)
        {
            ConsoleUi.Fail("CLIENT A", $"Fresh update failed: {clientAUpdate.ErrorMessage}");
            return;
        }

        ConsoleUi.Say("CLIENT A", ConsoleUi.ClientA, "Set name = \"Nora (edited on server)\" using the insert version.");
        ConsoleUi.Say("SERVER", ConsoleUi.Server, $"Accepted.   row version {Hex(clientAUpdate.CurrentRowVersion)}");
        ConsoleUi.Say("CLIENT B", ConsoleUi.ClientB, $"Still holding {Hex(clientBSnapshot)}    <- stale");
        PrintRow(server);
        ConsoleUi.Beat();

        ConsoleUi.Scene(3, "CLIENT B UPDATES WITH THE STALE VERSION");
        var staleUpdate = clientB.SafeUpdate(
            "User",
            new Dictionary<string, object> { ["name"] = ClientBName },
            $"id = {UserId}",
            clientBSnapshot);

        if (staleUpdate.ResultType != ResultType.Conflict || staleUpdate.Conflict is null)
        {
            ConsoleUi.Fail("CLIENT B", $"Expected a conflict, got {staleUpdate.ResultType}: {staleUpdate.ErrorMessage}");
            return;
        }

        ConsoleUi.Say("CLIENT B", ConsoleUi.ClientB, $"Tried name = \"{ClientBName}\" with the old version.");
        ConsoleUi.Say("SERVER", ConsoleUi.Conflict, "Rejected. The database row version is newer than client B's copy.");
        ConsoleUi.ConflictCard(
            staleUpdate.Conflict.ConflictType.ToString(),
            staleUpdate.ErrorMessage,
            staleUpdate.Conflict.Query);
        ConsoleUi.Say("CLIENT B", ConsoleUi.ClientB, $"Conflict queued.   ConflictsExist = {clientB.ConflictsExist}");
        ConsoleUi.Say("SERVER", ConsoleUi.Server, "The stored row stays as client A left it.");
        PrintRow(server);
        ConsoleUi.Beat();

        ConsoleUi.Scene(4, "CLIENT B RESOLVES WITH LAST-WRITER-WINS");
        var resolved = clientB.ResolveConflicts();
        if (resolved.ResultType != ResultType.Success)
        {
            ConsoleUi.Fail("CLIENT B", $"LWW resolution failed: {resolved.ErrorMessage}");
            PrintRow(server);
            return;
        }

        ServerRow finalRow = ReadRow(server);
        ConsoleUi.Say("CLIENT B", ConsoleUi.ClientB, "ResolveConflicts()  ->  LWW executes the queued UPDATE.");
        ConsoleUi.Say("SERVER", ConsoleUi.Server, $"Applied client B's write.   ConflictsExist = {clientB.ConflictsExist}");
        PrintRow(finalRow);

        bool won = finalRow.Name == ClientBName && !clientB.ConflictsExist;
        ConsoleUi.Verdict(won, ClientBName, finalRow.Name);
    }

    private static void PrintRow(OfflineDatabase server) => PrintRow(ReadRow(server));

    private static void PrintRow(ServerRow row)
    {
        if (!row.Found)
        {
            ConsoleUi.Say("SERVER", ConsoleUi.Dim, "User row is absent.");
            return;
        }

        ConsoleUi.Say("SERVER", ConsoleUi.Dim, $"stored name = \"{row.Name}\"    version {Hex(row.Version)}");
    }

    private static ServerRow ReadRow(OfflineDatabase server)
    {
        string? name = null;
        byte[] version = Array.Empty<byte>();
        bool found = false;

        server.ExecuteUnsafeQuery(
            $"SELECT [name], [OfflineSqlRowVersion] FROM [User] WHERE id = {UserId};",
            reader =>
            {
                if (!reader.Read())
                    return;

                found = true;
                name = reader.IsDBNull(0) ? null : reader.GetString(0);
                byte[] raw = (byte[])reader.GetValue(1);
                version = new byte[raw.Length];
                Buffer.BlockCopy(raw, 0, version, 0, raw.Length);
            });

        return new ServerRow(found, name, version);
    }

    private static string Hex(byte[] version) =>
        version.Length == 0 ? "(none)" : "0x" + Convert.ToHexString(version);

    private readonly record struct ServerRow(bool Found, string? Name, byte[] Version);
}

internal static class ConsoleUi
{
    public const string Server = "\u001b[96m";
    public const string ClientA = "\u001b[92m";
    public const string ClientB = "\u001b[95m";
    public const string Conflict = "\u001b[93m";
    public const string Bad = "\u001b[91m";
    public const string Dim = "\u001b[90m";
    public const string Bold = "\u001b[1m";
    private const string Reset = "\u001b[0m";

    private static bool _color;

    public static void Prepare()
    {
        Console.OutputEncoding = Encoding.UTF8;
        _color = !Console.IsOutputRedirected && EnableVirtualTerminal();
    }

    public static void Banner()
    {
        const int width = 62;
        WriteLine($"{Bold}{Server}╔{new string('═', width)}╗{Reset}");
        Frame("OFFLINE SQL", bold: true);
        Frame("insert, then a stale update, then last-writer-wins", bold: false);
        WriteLine($"{Bold}{Server}╚{new string('═', width)}╝{Reset}");
        Console.WriteLine();
    }

    private static void Frame(string text, bool bold)
    {
        const int width = 62;
        string body = "  " + text;
        string padded = body.PadRight(width);
        string ink = bold ? Bold : Dim;
        WriteLine($"{Bold}{Server}║{Reset}{ink}{padded}{Reset}{Bold}{Server}║{Reset}");
    }

    public static void Cast()
    {
        WriteLine($"{Dim}CAST{Reset}");
        Say("SERVER", Server, "The [User] row. A write lands only when the client version is still current.");
        Say("CLIENT A", ClientA, "Nora. Online. Inserts the row, then edits it.");
        Say("CLIENT B", ClientB, "Sam. Offline. Keeps the version from the insert, then writes late.");
        Console.WriteLine();
    }

    public static void Scene(int number, string title)
    {
        WriteLine($"{Bold}── SCENE {number}   {title}{Reset}");
    }

    public static void Say(string role, string color, string message)
    {
        WriteLine($"  {color}{Bold}{role.PadRight(8)}{Reset}  {message}");
    }

    public static void ConflictCard(string conflictType, string? message, string query)
    {
        WriteLine($"  {Conflict}┌─ conflict   {conflictType}{Reset}");
        WriteLine($"  {Conflict}│{Reset}  {message}");
        WriteLine($"  {Conflict}│{Reset}  {Dim}{query}{Reset}");
        WriteLine($"  {Conflict}└{new string('─', 58)}{Reset}");
    }

    public static void Verdict(bool won, string expectedName, string? actualName)
    {
        Console.WriteLine();
        if (won)
        {
            WriteLine($"{Bold}{ClientA}LAST WRITER WINS{Reset}");
            WriteLine("Client B's queued update replaced the newer row already stored on the server.");
            WriteLine($"Server name is now \"{expectedName}\".");
            return;
        }

        WriteLine($"{Bold}{Bad}SIMULATION DID NOT END AS EXPECTED{Reset}");
        WriteLine($"Expected \"{expectedName}\", server has \"{actualName}\".");
    }

    public static void Fail(string role, string message) => Say(role, Bad, message);

    public static void Beat()
    {
        Thread.Sleep(400);
        Console.WriteLine();
    }

    private static void WriteLine(string text)
    {
        Console.WriteLine(_color ? text : Strip(text));
    }

    private static string Strip(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\u001b')
            {
                builder.Append(text[i]);
                continue;
            }

            while (i < text.Length && text[i] != 'm')
                i++;
        }

        return builder.ToString();
    }

    private static bool EnableVirtualTerminal()
    {
        if (!OperatingSystem.IsWindows())
            return true;

        nint handle = GetStdHandle(-11);
        if (handle == 0 || handle == -1)
            return false;

        if (!GetConsoleMode(handle, out uint mode))
            return false;

        return SetConsoleMode(handle, mode | 0x0004);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(nint hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(nint hConsoleHandle, uint dwMode);
}
