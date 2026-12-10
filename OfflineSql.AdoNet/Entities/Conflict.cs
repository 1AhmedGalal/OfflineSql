using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OfflineSql.AdoNet.Types;

namespace OfflineSql.AdoNet.Entities
{
    /// <summary>
    /// Represents a synchronization conflict detected during an offline SQL operation, including the
    /// remedial SQL statement, observed row version, and conflict category.
    /// </summary>
    public record Conflict
    {
        /// <summary>
        /// Gets the name of the table where the conflict occurred.
        /// </summary>
        public string TableName { get; init; } = null!;

        /// <summary>
        /// Gets the SQL statement generated to reconcile or retry the conflicting change.
        /// </summary>
        public string Query { get; init; } = null!;

        /// <summary>
        /// Gets the <c>OfflineSqlRowVersion</c> byte array observed in the database when the conflict was detected.
        /// </summary>
        public byte[] CurrentRowVersion { get; init; } = null!;

        /// <summary>
        /// Gets the category of conflict encountered during execution.
        /// </summary>
        public ConflictType ConflictType { get; init; }
    }
}