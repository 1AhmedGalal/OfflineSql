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
    { "id", 97 },
    { "name", "test97" }
};
var res = offlineSql.SafeInsert("User", keyValues);
//offlineSql.SafeInsert("User", keyValues);

offlineSql.SafeDelete("User", "id = 97", res.CurrentRowVersion);



