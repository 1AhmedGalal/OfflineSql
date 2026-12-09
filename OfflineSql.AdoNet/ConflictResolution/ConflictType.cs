using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.ConflictResolution
{
    public enum ConflictType
    {
        InsertDuplicateKey = 0,
        UpdateRowVersionMismatch = 1,
        UpdateRowNotFound = 2,
    }
}
