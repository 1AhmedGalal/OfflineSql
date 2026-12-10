using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using OfflineSql.AdoNet.Types;

namespace OfflineSql.AdoNet.Entities
{
    public record Conflict
    {
        public string TableName { get; init; } = null!;

        public string Query { get; init; } = null!;

        public byte[] CurrentRowVersion { get; init; } = null!;

        public ConflictType ConflictType { get; init; }
    }
}
