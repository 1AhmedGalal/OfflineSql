/*
create database OfflineSqlDb;

use OfflineSqlDb;

CREATE TABLE [User](id int PRIMARY KEY, name varchar(100), OfflineSqlRowVersion rowversion, OfflineSqlRowGuid UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(),);

insert into [User] (id, [name])
values (1, 'ahmed'), (2, 'galal'), (3, 'hamed')

select * from [user]
 */


using OfflineSql.AdoNet;

string connectionString = "Server=DESKTOP-40BVR0R\\SQLEXPRESS;Database=OfflineSqlDb;Integrated Security=True;TrustServerCertificate=True;";
OfflineSql.AdoNet.OfflineSql offlineSql = new OfflineSql.AdoNet.OfflineSql(connectionString, OfflineSql.AdoNet.ConflictResolution.ResolutionStrategyType.LWW);

Dictionary<string, object> keyValues;
keyValues = new Dictionary<string, object>
{
    { "id", 66 },
    { "name", "test66" }
};
var res = offlineSql.SafeInsert("User", keyValues);

keyValues["name"] = "test66_updated";
 res = offlineSql.SafeUpdate("User", keyValues, "id = 66", res.CurrentRowVersion);

//offlineSql.SafeInsert("User", keyValues);

//offlineSql.SafeDelete("User", "id = ", res.CurrentRowVersion);



