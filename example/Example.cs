using System.Data;
using Dapper;
#if COMPARE
[module: DapperAot]
[module: SqlSyntax(SqlSyntax.SqlServer)]
#endif

public class UserDto
{
    public int UserId { get; set; }
    public string FirstName { get; set; } = string.Empty;
}
public class Example
{
    public object Read(IDbConnection db) =>
        db.Query<UserDto>("SELECT USER_ID AS UserId, FIRST_NAME AS FristName FROM Users");
}

public class ParameterExamples
{
    public object WrongName(IDbConnection db) =>
        db.Query<UserDto>("SELECT UserId, FirstName FROM Users WHERE UserId = @UserId", new { Id = 1 });
    public object Missing(IDbConnection db) =>
        db.Query<UserDto>("SELECT UserId, FirstName FROM Users WHERE UserId = @UserId");
    public object Extra(IDbConnection db) =>
        db.Query<UserDto>("SELECT UserId, FirstName FROM Users WHERE UserId = @UserId", new { UserId = 1, Extra = 2 });
    public object Local(IDbConnection db)
    {
        var sql = "SELECT UserId, FirstName FROM Users WHERE UserId = @UserId";
        return db.Query<UserDto>(sql, new { Id = 1 });
    }
    public object Valid(IDbConnection db) =>
        db.Query<UserDto>("SELECT UserId, FirstName FROM Users WHERE UserId = @UserId", new { UserId = 1 });
}

public class ProjectionExamples
{
    public object Duplicate(IDbConnection db) =>
        db.Query<UserDto>("SELECT u.Id AS UserId, t.Id AS UserId FROM Users u JOIN Teams t ON t.Id = u.TeamId");
}
