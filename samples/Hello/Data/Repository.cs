using Microsoft.Data.Sqlite;
namespace Demo;
public sealed record Todo(int Id,string Text,bool Done,int Version);
public sealed record Article(int Id,string Owner,string Title,string Slug,string Body,bool Published,int Version);
public sealed class Repository
{
    readonly string connection;
    public Repository(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);connection=new SqliteConnectionStringBuilder{DataSource=file,DefaultTimeout=10}.ToString();
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS todos(id INTEGER PRIMARY KEY AUTOINCREMENT,owner TEXT NOT NULL,text TEXT NOT NULL,done INTEGER NOT NULL DEFAULT 0,version INTEGER NOT NULL DEFAULT 1);CREATE TABLE IF NOT EXISTS posts(id INTEGER PRIMARY KEY AUTOINCREMENT,owner TEXT NOT NULL,title TEXT NOT NULL,slug TEXT NOT NULL UNIQUE,body TEXT NOT NULL DEFAULT '',published INTEGER NOT NULL DEFAULT 0,version INTEGER NOT NULL DEFAULT 1);";cmd.ExecuteNonQuery();
    }
    SqliteConnection Open(){var db=new SqliteConnection(connection);db.Open();return db;}
    static SqliteCommand Command(SqliteConnection db,string sql,params(string Key,object Value)[] values){var command=db.CreateCommand();command.CommandText=sql;foreach(var value in values)command.Parameters.AddWithValue(value.Key,value.Value);return command;}
    public List<Todo> Todos(string owner){using var db=Open();using var cmd=Command(db,"SELECT id,text,done,version FROM todos WHERE owner=$owner ORDER BY id DESC LIMIT 100",("$owner",owner));using var reader=cmd.ExecuteReader();var rows=new List<Todo>();while(reader.Read())rows.Add(new(reader.GetInt32(0),reader.GetString(1),reader.GetBoolean(2),reader.GetInt32(3)));return rows;}
    public void AddTodo(string owner,string text){using var db=Open();using var cmd=Command(db,"INSERT INTO todos(owner,text)VALUES($owner,$text)",("$owner",owner),("$text",text));cmd.ExecuteNonQuery();}
    public string SetTodo(string owner,int id,int version,bool? done)
    {
        using var db=Open();using var cmd=Command(db,done is null?"DELETE FROM todos WHERE id=$id AND owner=$owner AND version=$version":"UPDATE todos SET done=$done,version=version+1 WHERE id=$id AND owner=$owner AND version=$version",("$owner",owner),("$id",id),("$version",version),("$done",done is true?1:0));
        if(cmd.ExecuteNonQuery()==1)return "ok";using var exists=Command(db,"SELECT COUNT(*) FROM todos WHERE id=$id AND owner=$owner",("$id",id),("$owner",owner));return Convert.ToInt32(exists.ExecuteScalar())==0?"missing":"conflict";
    }
    public List<Article> Posts(string? owner=null,bool editor=false)
    {
        using var db=Open();using var cmd=Command(db,owner is null?"SELECT id,owner,title,slug,body,published,version FROM posts WHERE published=1 ORDER BY id DESC LIMIT 100":"SELECT id,owner,title,slug,body,published,version FROM posts WHERE $editor=1 OR owner=$owner ORDER BY id DESC LIMIT 100",("$owner",owner??""),("$editor",editor?1:0));using var reader=cmd.ExecuteReader();var rows=new List<Article>();while(reader.Read())rows.Add(Read(reader));return rows;
    }
    static Article Read(SqliteDataReader r)=>new(r.GetInt32(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetBoolean(5),r.GetInt32(6));
    public Article? Published(string slug){using var db=Open();using var cmd=Command(db,"SELECT id,owner,title,slug,body,published,version FROM posts WHERE slug=$slug AND published=1",("$slug",slug));using var reader=cmd.ExecuteReader();return reader.Read()?Read(reader):null;}
    public Article? Editable(int id,string owner,bool editor){using var db=Open();using var cmd=Command(db,"SELECT id,owner,title,slug,body,published,version FROM posts WHERE id=$id AND ($editor=1 OR(owner=$owner AND published=0))",("$id",id),("$editor",editor?1:0),("$owner",owner));using var reader=cmd.ExecuteReader();return reader.Read()?Read(reader):null;}
    public int Create(string owner){using var db=Open();using var cmd=Command(db,"INSERT INTO posts(owner,title,slug)VALUES($owner,'Tulisan baru',$slug);SELECT last_insert_rowid();",("$owner",owner),("$slug",Guid.NewGuid().ToString("N")));return Convert.ToInt32(cmd.ExecuteScalar());}
    public string Save(int id,string owner,bool editor,int version,string title,string slug,string body)
    {
        using var db=Open();using var cmd=Command(db,"UPDATE posts SET title=$title,slug=$slug,body=$body,version=version+1 WHERE id=$id AND version=$version AND ($editor=1 OR(owner=$owner AND published=0))",("$id",id),("$version",version),("$editor",editor?1:0),("$owner",owner),("$title",title),("$slug",slug),("$body",body));
        try{if(cmd.ExecuteNonQuery()==1)return "ok";}catch(SqliteException e)when(e.SqliteExtendedErrorCode==2067){return "slug";}
        return Editable(id,owner,editor) is null?"missing":"conflict";
    }
    public string Publish(int id,int version)
    {
        using var db=Open();using var cmd=Command(db,"UPDATE posts SET published=1,version=version+1 WHERE id=$id AND version=$version AND length(trim(body))>0",("$id",id),("$version",version));if(cmd.ExecuteNonQuery()==1)return "ok";
        var row=Editable(id,"",true);return row is null?"missing":row.Version!=version?"conflict":"empty";
    }
}
