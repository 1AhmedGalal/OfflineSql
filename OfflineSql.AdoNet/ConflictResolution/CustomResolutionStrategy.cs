using OfflineSql.AdoNet.Entities;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using OfflineSql.AdoNet.SqlResult;

namespace OfflineSql.AdoNet.ConflictResolution
{
    internal class CustomResolutionStrategy : IResolutionStrategy
    {
        private readonly object _lock = new object();
        private readonly Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> _resolveFunc;

        internal CustomResolutionStrategy(Func<ConcurrentDictionary<Guid, ConcurrentBag<Conflict>>, Result> resolveFunc)
        {
            _resolveFunc = resolveFunc ?? throw new ArgumentNullException(nameof(resolveFunc));
        }

        public Result Resolve(ref ConcurrentDictionary<Guid, ConcurrentBag<Conflict>> conflicts, ref bool canExecuteSafeCommand, string connectionString)
        {
            lock (_lock)
            {
                canExecuteSafeCommand = false;

                if (conflicts is null || conflicts.IsEmpty)
                {
                    canExecuteSafeCommand = true;
                    return new Result
                    {
                        ResultType = ResultType.Success,
                        ErrorMessage = null,
                        Conflict = null
                    };
                }

                Result result = _resolveFunc(conflicts);
                canExecuteSafeCommand = true;

                return result;
            }
        }
    }
}