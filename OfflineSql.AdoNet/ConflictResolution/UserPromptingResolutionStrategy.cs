using OfflineSql.AdoNet.Entities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal sealed class UserPromptingResolutionStrategy : IResolutionStrategy
    {
        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString)
        {
            return new Result();
        }
    }
}
