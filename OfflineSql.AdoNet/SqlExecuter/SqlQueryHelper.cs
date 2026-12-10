using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.SqlExecuter
{
    static internal class SqlQueryHelper
    {
        internal static string SanitizeIdentifier(string identifier)
        {
            string trimmed = identifier.Trim().Trim('[', ']');
            return $"[{trimmed.Replace("]", "]]")}]";
        }

        internal static string NormalizeWhereClause(string whereClause)
        {
            if (string.IsNullOrWhiteSpace(whereClause))
                throw new ArgumentException("WHERE clause cannot be null or empty.", nameof(whereClause));

            string trimmed = whereClause.Trim();
            return trimmed.StartsWith("WHERE ", StringComparison.OrdinalIgnoreCase)
                ? trimmed[6..].Trim()
                : trimmed;
        }

        internal static void AddParameters(SqlCommand command, IReadOnlyList<object> values)
        {
            for (int i = 0; i < values.Count; i++)
            {
                object val = values[i] ?? DBNull.Value;
                command.Parameters.AddWithValue($"@p{i}", val);
            }
        }

        internal static Guid ExtractRowGuidOrNew(Dictionary<string, object> data)
        {
            if (data.TryGetValue("OfflineSqlRowGuid", out var raw))
            {
                if (raw is Guid g) return g;
                if (raw is string s && Guid.TryParse(s, out var parsed)) return parsed;
            }
            return Guid.NewGuid();
        }

        internal static byte[] ExtractRowVersion(Dictionary<string, object> data)
        {
            if (data.TryGetValue("OfflineSqlRowVersion", out var raw) && raw is byte[] bytes)
            {
                return bytes;
            }
            return Array.Empty<byte>();
        }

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

        internal static string BuildUpdateQueryFromData(string safeTable, Dictionary<string, object> data)
        {
            string where = data.ContainsKey("OfflineSqlRowGuid")
                ? $"[OfflineSqlRowGuid] = {FormatSqlLiteral(data["OfflineSqlRowGuid"])}"
                : "1 = 0";

            return BuildUpdateQueryWithWhere(safeTable, data, where);
        }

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
