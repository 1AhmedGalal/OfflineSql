using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.Types
{
    /// <summary>
    /// Specifies the kind of synchronization conflict detected during an offline SQL operation.
    /// </summary>
    public enum ConflictType
    {
        /// <summary>
        /// An insert failed due to a duplicate primary or unique key constraint violation.
        /// </summary>
        InsertDuplicateKey = 0,

        /// <summary>
        /// An update or delete encountered a row version in the database newer than the caller's expected row version.
        /// </summary>
        UpdateRowVersionMismatch = 1,

        /// <summary>
        /// An update targeted a row that no longer exists in the database.
        /// </summary>
        UpdateRowNotFound = 2,
    }
}