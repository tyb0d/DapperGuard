using System;
using Dapper;
using Microsoft.Data.Sqlite;

// Synthetic data only. Reproduce the binding failure, without any application code.
using var db = new SqliteConnection("Data Source=:memory:");
db.Open();
db.Execute("CREATE TABLE Sample (Id INTEGER, Label TEXT, Kind TEXT)");
db.Execute("INSERT INTO Sample VALUES (1, 'apple', 'fruit'), (1, 'pear', 'fruit')");
var supplied = new { itemId = 1, label = "apple", kind = "fruit" };
try
{
    db.Execute("DELETE FROM Sample WHERE Id=@itemId AND @label=@value AND Kind=@kind", supplied);
    throw new Exception("Expected the provider to reject @value");
}
catch (InvalidOperationException ex) when (ex.Message.Contains("@value"))
{
    Console.WriteLine("PASS provider rejected missing @value");
}
if (db.Execute("DELETE FROM Sample WHERE Id=@itemId AND Label=@label AND Kind=@kind", supplied) != 1 ||
    db.QuerySingle<string>("SELECT Label FROM Sample") != "pear") throw new Exception("Unexpected remaining rows");
Console.WriteLine("PASS corrected predicate matched only the intended row");
