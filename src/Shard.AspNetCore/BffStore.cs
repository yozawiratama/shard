using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;

namespace Shard.AspNetCore;
public sealed record BffSession(string AccessToken,string? RefreshToken,DateTimeOffset AccessExpires,DateTimeOffset SessionExpires,string? IdToken=null);
public interface IBffSessionStore
{
    Task<BffSession?> Get(string id,CancellationToken ct=default);
    Task Set(string id,BffSession session,CancellationToken ct=default);
    Task Delete(string id,CancellationToken ct=default);
    Task<IAsyncDisposable> Lease(string id,CancellationToken ct=default);
}
// Multiple processes on one host can share this DB/key ring. For multiple hosts,
// replace IBffSessionStore with an atomic database/Redis lease implementation.
public sealed class SqliteBffSessionStore:IBffSessionStore
{
    readonly string connection;readonly IDataProtector protector;
    public SqliteBffSessionStore(BffOptions options,IDataProtectionProvider protection)
    {
        var file=Path.GetFullPath(options.DatabasePath);Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        connection=new SqliteConnectionStringBuilder{DataSource=file,DefaultTimeout=10}.ToString();protector=protection.CreateProtector("Shard.Bff.Sessions.v1");
        using var db=Open();using var command=db.CreateCommand();command.CommandText="CREATE TABLE IF NOT EXISTS sessions(id TEXT PRIMARY KEY,payload TEXT NOT NULL,expires INTEGER NOT NULL);CREATE TABLE IF NOT EXISTS leases(id TEXT PRIMARY KEY,owner TEXT NOT NULL,expires INTEGER NOT NULL);";command.ExecuteNonQuery();
    }
    SqliteConnection Open(){var db=new SqliteConnection(connection);db.Open();return db;}
    public async Task<BffSession?> Get(string id,CancellationToken ct=default)
    {
        using var db=Open();using var command=db.CreateCommand();command.CommandText="SELECT payload FROM sessions WHERE id=$id AND expires>$now";command.Parameters.AddWithValue("$id",id);command.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if(await command.ExecuteScalarAsync(ct) is not string data)return null;
        try{return JsonSerializer.Deserialize<BffSession>(protector.Unprotect(data));}catch(CryptographicException){return null;}
    }
    public async Task Set(string id,BffSession session,CancellationToken ct=default)
    {
        using var db=Open();using var command=db.CreateCommand();command.CommandText="INSERT INTO sessions(id,payload,expires) VALUES($id,$payload,$expires) ON CONFLICT(id) DO UPDATE SET payload=excluded.payload,expires=excluded.expires;DELETE FROM sessions WHERE expires<$now;";
        command.Parameters.AddWithValue("$id",id);command.Parameters.AddWithValue("$payload",protector.Protect(JsonSerializer.Serialize(session)));command.Parameters.AddWithValue("$expires",session.SessionExpires.ToUnixTimeSeconds());command.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToUnixTimeSeconds());await command.ExecuteNonQueryAsync(ct);
    }
    public async Task Delete(string id,CancellationToken ct=default)
    {using var db=Open();using var command=db.CreateCommand();command.CommandText="DELETE FROM sessions WHERE id=$id";command.Parameters.AddWithValue("$id",id);await command.ExecuteNonQueryAsync(ct);}
    public async Task<IAsyncDisposable> Lease(string id,CancellationToken ct=default)
    {
        var owner=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));var deadline=DateTimeOffset.UtcNow.AddSeconds(15);
        while(DateTimeOffset.UtcNow<deadline)
        {
            using var db=Open();using var command=db.CreateCommand();command.CommandText="INSERT INTO leases(id,owner,expires) VALUES($id,$owner,$expires) ON CONFLICT(id) DO UPDATE SET owner=excluded.owner,expires=excluded.expires WHERE leases.expires<$now";
            command.Parameters.AddWithValue("$id",id);command.Parameters.AddWithValue("$owner",owner);command.Parameters.AddWithValue("$expires",DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeMilliseconds());command.Parameters.AddWithValue("$now",DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if(await command.ExecuteNonQueryAsync(ct)==1)return new SessionLease(this,id,owner);await Task.Delay(75,ct);
        }
        throw new TimeoutException("BFF session is busy.");
    }
    sealed class SessionLease(SqliteBffSessionStore store,string id,string owner):IAsyncDisposable
    {
        public async ValueTask DisposeAsync(){using var db=store.Open();using var command=db.CreateCommand();command.CommandText="DELETE FROM leases WHERE id=$id AND owner=$owner";command.Parameters.AddWithValue("$id",id);command.Parameters.AddWithValue("$owner",owner);await command.ExecuteNonQueryAsync();}
    }
}
