using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.ConflictResolution
{
    public record Conflict
    {
        public string TableName { get; init; } = null!;

        public string Query { get; init; } = null!;

        public byte[] CurrentRowVersion { get; init; } = null!;

        public ConflictType ConflictType { get; init; }
    }
}
