using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.SqlExecuter
{
    /// <summary>
    /// Provides internal helper methods for formatting SQL Server identifiers, literals, predicates,
    /// parameters, and row-version byte arrays used by offline synchronization operations.
    /// </summary>
    static internal class SqlQueryHelper
    {
        /// <summary>
        /// Wraps a SQL Server identifier in square brackets and escapes embedded closing brackets.
        /// </summary>
        /// <param name="identifier">The raw identifier name to sanitize.</param>
        /// <returns>A bracket-enclosed SQL Server identifier string.</returns>
        internal static string SanitizeIdentifier(string identifier)
        {
            string trimmed = identifier.Trim().Trim('[', ']');
            return $"[{trimmed.Replace("]", "]]")}]";
        }

        /// <summary>
        /// Validates and normalizes a SQL <c>WHERE</c> clause by stripping a leading <c>WHERE</c> keyword if present.
        /// </summary>
        /// <param name="whereClause">The raw <c>WHERE</c> clause or predicate expression.</param>
        /// <returns>The trimmed predicate without a leading <c>WHERE</c> keyword.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="whereClause"/> is <see langword="null"/>, empty, or whitespace.</exception>
        internal static string NormalizeWhereClause(string whereClause)
        {
            if (string.IsNullOrWhiteSpace(whereClause))
                throw new ArgumentException("WHERE clause cannot be null or empty.", nameof(whereClause));

            string trimmed = whereClause.Trim();
            return trimmed.StartsWith("WHERE ", StringComparison.OrdinalIgnoreCase)
                ? trimmed[6..].Trim()
                : trimmed;
        }

        /// <summary>
        /// Adds positional <c>@p0</c>, <c>@p1</c>, ... parameters to <paramref name="command"/> for each value in <paramref name="values"/>.
        /// </summary>
        /// <param name="command">The <see cref="SqlCommand"/> to receive the parameters.</param>
        /// <param name="values">The ordered collection of parameter values; <see langword="null"/> entries are converted to <see cref="DBNull.Value"/>.</param>
        internal static void AddParameters(SqlCommand command, IReadOnlyList<object> values)
        {
            for (int i = 0; i < values.Count; i++)
            {
                object val = values[i] ?? DBNull.Value;
                command.Parameters.AddWithValue($"@p{i}", val);
            }
        }

        /// <summary>
        /// Extracts an <see cref="OfflineSqlRowGuid"/> value from <paramref name="data"/> if present and valid,
        /// or generates a new <see cref="Guid"/>.
        /// </summary>
        /// <param name="data">A dictionary of column names and values.</param>
        /// <returns>The parsed <see cref="Guid"/> from <c>OfflineSqlRowGuid</c>, or a newly generated <see cref="Guid"/>.</returns>
        internal static Guid ExtractRowGuidOrNew(Dictionary<string, object> data)
        {
            if (data.TryGetValue("OfflineSqlRowGuid", out var raw))
            {
                if (raw is Guid g) return g;
                if (raw is string s && Guid.TryParse(s, out var parsed)) return parsed;
            }
            return Guid.NewGuid();
        }

        /// <summary>
        /// Extracts the <see cref="OfflineSqlRowVersion"/> byte array from <paramref name="data"/> if present.
        /// </summary>
        /// <param name="data">A dictionary of column names and values.</param>
        /// <returns>The <see cref="byte"/> array from <c>OfflineSqlRowVersion</c>, or <see cref="Array.Empty{T}"/> if missing or not a byte array.</returns>
        internal static byte[] ExtractRowVersion(Dictionary<string, object> data)
        {
            if (data.TryGetValue("OfflineSqlRowVersion", out var raw) && raw is byte[] bytes)
            {
                return bytes;
            }
            return Array.Empty<byte>();
        }

        /// <summary>
        /// Builds a SQL <c>INSERT</c> statement from <paramref name="data"/>, omitting <c>OfflineSqlRowVersion</c>.
        /// </summary>
        /// <param name="safeTable">The sanitized target table identifier.</param>
        /// <param name="data">A dictionary mapping column names to values to insert.</param>
        /// <returns>A SQL <c>INSERT INTO</c> statement with inline formatted literals.</returns>
        internal static string BuildInsertQueryFromData(string safeTable, Dictionary<string, object> data)
        {
            var cols = new List<string>();
            var vals = new List<string>();

            foreach (var kvp in data)
            {
                if (kvp.Key.Equals("OfflineSqlRowVersion", StringComparison.OrdinalIgnoreCase))
                    continue;

                cols.Add(SanitizeIdentifier(kvp.Key));
                vals.Add(FormatSqlLiteral(kvp.Value));
            }

            return $"INSERT INTO {safeTable} ({string.Join(", ", cols)}) VALUES ({string.Join(", ", vals)});";
        }

        /// <summary>
        /// Builds a SQL <c>UPDATE</c> statement from <paramref name="data"/> filtered by <c>OfflineSqlRowGuid</c>,
        /// or <c>1 = 0</c> if <c>OfflineSqlRowGuid</c> is not present.
        /// </summary>
        /// <param name="safeTable">The sanitized target table identifier.</param>
        /// <param name="data">A dictionary mapping column names to updated values.</param>
        /// <returns>A SQL <c>UPDATE</c> statement targeting the row's <c>OfflineSqlRowGuid</c>.</returns>
        internal static string BuildUpdateQueryFromData(string safeTable, Dictionary<string, object> data)
        {
            string where = data.ContainsKey("OfflineSqlRowGuid")
                ? $"[OfflineSqlRowGuid] = {FormatSqlLiteral(data["OfflineSqlRowGuid"])}"
                : "1 = 0";

            return BuildUpdateQueryWithWhere(safeTable, data, where);
        }

        /// <summary>
        /// Builds a SQL <c>UPDATE</c> statement from <paramref name="data"/> using a caller-supplied <paramref name="where"/> predicate,
        /// omitting <c>OfflineSqlRowVersion</c>.
        /// </summary>
        /// <param name="safeTable">The sanitized target table identifier.</param>
        /// <param name="data">A dictionary mapping column names to updated values.</param>
        /// <param name="where">The SQL <c>WHERE</c> condition applied to the update.</param>
        /// <returns>A SQL <c>UPDATE</c> statement with inline formatted literals.</returns>
        internal static string BuildUpdateQueryWithWhere(string safeTable, Dictionary<string, object> data, string where)
        {
            var assignments = new List<string>();
            foreach (var kvp in data)
            {
                if (kvp.Key.Equals("OfflineSqlRowVersion", StringComparison.OrdinalIgnoreCase))
                    continue;

                assignments.Add($"{SanitizeIdentifier(kvp.Key)} = {FormatSqlLiteral(kvp.Value)}");
            }

            return $"UPDATE {safeTable} SET {string.Join(", ", assignments)} WHERE {where};";
        }

        /// <summary>
        /// Formats a .NET value as a SQL Server literal string using invariant culture and single-quote escaping.
        /// </summary>
        /// <param name="value">The value to format as a SQL literal.</param>
        /// <returns>A SQL Server literal representation of <paramref name="value"/>.</returns>
        internal static string FormatSqlLiteral(object? value)
        {
            return value switch
            {
                null or DBNull => "NULL",
                bool b => b ? "1" : "0",
                byte or short or int or long or decimal or double or float => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!,
                Guid g => $"'{g}'",
                DateTime dt => $"'{dt:yyyy-MM-dd HH:mm:ss.fff}'",
                DateTimeOffset dto => $"'{dto:yyyy-MM-dd HH:mm:ss.fff zzz}'",
                byte[] bytes => ToHexLiteral(bytes),
                _ => $"'{value.ToString()!.Replace("'", "''")}'"
            };
        }

        /// <summary>
        /// Converts a byte array into a SQL Server hexadecimal literal prefixed with <c>0x</c>.
        /// </summary>
        /// <param name="bytes">The byte array to encode.</param>
        /// <returns>A <c>0x</c>-prefixed uppercase hexadecimal string, or <c>"0x"</c> if empty.</returns>
        internal static string ToHexLiteral(byte[] bytes)
        {
            if (bytes.Length == 0) return "0x";
            var sb = new StringBuilder(bytes.Length * 2 + 2);
            sb.Append("0x");
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("X2"));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Builds a SQL <c>WHERE</c> equality/nullability predicate from matching key columns in <paramref name="data"/>,
        /// or <c>"1 = 0"</c> if no key columns are present.
        /// </summary>
        /// <param name="keyColumns">The ordered key column names to match against <paramref name="data"/>.</param>
        /// <param name="data">A dictionary of column names and values.</param>
        /// <returns>A combined <c>AND</c> predicate string, or <c>"1 = 0"</c> when no key columns match.</returns>
        internal static string BuildKeyColumnWhere(List<string> keyColumns, Dictionary<string, object> data)
        {
            var lookupMap = new Dictionary<string, object>(data, StringComparer.OrdinalIgnoreCase);
            var conditions = new List<string>();

            foreach (string keyCol in keyColumns)
            {
                if (!lookupMap.TryGetValue(keyCol, out object? val))
                    continue;

                string col = SanitizeIdentifier(keyCol);
                if (val is null or DBNull)
                {
                    conditions.Add($"{col} IS NULL");
                }
                else
                {
                    conditions.Add($"{col} = {FormatSqlLiteral(val)}");
                }
            }

            return conditions.Count > 0 ? string.Join(" AND ", conditions) : "1 = 0";
        }

        /// <summary>
        /// Compares two row-version byte arrays lexicographically, treating <see langword="null"/> and empty arrays as equal to each other
        /// and less than any non-empty array.
        /// </summary>
        /// <param name="left">The first row-version byte array to compare.</param>
        /// <param name="right">The second row-version byte array to compare.</param>
        /// <returns>
        /// A negative integer if <paramref name="left"/> is less than <paramref name="right"/>, zero if equal,
        /// or a positive integer if <paramref name="left"/> is greater than <paramref name="right"/>.
        /// </returns>
        internal static int CompareRowVersion(byte[]? left, byte[]? right)
        {
            if (left is null || left.Length == 0)
                return right is null || right.Length == 0 ? 0 : -1;
            if (right is null || right.Length == 0)
                return 1;

            int minLen = Math.Min(left.Length, right.Length);
            for (int i = 0; i < minLen; i++)
            {
                int cmp = left[i].CompareTo(right[i]);
                if (cmp != 0)
                    return cmp;
            }

            return left.Length.CompareTo(right.Length);
        }

        /// <summary>
        /// Creates a defensive copy of a row-version byte array.
        /// </summary>
        /// <param name="source">The source byte array to copy.</param>
        /// <returns>A new <see cref="byte"/> array containing the copied bytes, or <see cref="Array.Empty{T}"/> if <paramref name="source"/> is null or empty.</returns>
        internal static byte[] DeepCopyRowVersion(byte[]? source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<byte>();

            byte[] copy = new byte[source.Length];
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
            return copy;
        }
    }
}