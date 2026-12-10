/*
create database OfflineSqlDb;

use OfflineSqlDb;

CREATE TABLE [User](id int PRIMARY KEY, name varchar(100), OfflineSqlRowVersion rowversion, OfflineSqlRowGuid UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),);

insert into [User] (id, [name])
values (1, 'ahmed'), (2, 'galal'), (3, 'hamed')

select * from [user]
 */

using OfflineSql.AdoNet.Types;

string connectionString = "Server=DESKTOP-40BVR0R\\SQLEXPRESS;Database=OfflineSqlDb;Integrated Security=True;TrustServerCertificate=True;";
OfflineSql.AdoNet.SqlExecuter.OfflineSql offlineSql = new OfflineSql.AdoNet.SqlExecuter.OfflineSql(connectionString);

Dictionary<string, object> keyValues;
keyValues = new Dictionary<string, object>
{
    { "id", 105 },
    { "name", "105" }
};
var res = offlineSql.SafeInsert("User", keyValues);

keyValues["name"] = "105_updated";
 res = offlineSql.SafeUpdate("User", keyValues, "id = 105", res.CurrentRowVersion);

if(offlineSql.ConflictsExist)
{
    offlineSql.ResolveConflicts();
}

//offlineSql.SafeInsert("User", keyValues);

//offlineSql.SafeDelete("User", "id = ", res.CurrentRowVersion);



