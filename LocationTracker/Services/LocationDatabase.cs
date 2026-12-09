using LocationTracker.Models;
using SQLite;

namespace LocationTracker.Services;

/// <summary>
/// Saves and loads <see cref="LocationPoint"/> rows in a local SQLite database file
/// stored in the app's private data folder.
/// </summary>
public class LocationDatabase
{
    private const string DatabaseFileName = "locations.db3";

    private const SQLiteOpenFlags OpenFlags =
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache;

    private readonly string _databasePath;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private SQLiteAsyncConnection? _connection;

    /// <summary>Creates the database in the app's data directory.</summary>
    public LocationDatabase()
        : this(Path.Combine(FileSystem.AppDataDirectory, DatabaseFileName))
    {
    }

    /// <summary>Creates the database at a specific path (useful for tests).</summary>
    public LocationDatabase(string databasePath)
    {
        _databasePath = databasePath;
    }

    /// <summary>Full path of the database file, shown in the README and for debugging.</summary>
    public string DatabasePath => _databasePath;

    /// <summary>Opens the connection and creates the table the first time it is needed.</summary>
    private async Task<SQLiteAsyncConnection> GetConnectionAsync()
    {
        if (_connection is not null)
        {
            return _connection;
        }

        await _initLock.WaitAsync();
        try
        {
            if (_connection is null)
            {
                var connection = new SQLiteAsyncConnection(_databasePath, OpenFlags);
                await connection.CreateTableAsync<LocationPoint>();
                _connection = connection;
            }

            return _connection;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>Inserts one recorded location.</summary>
    public async Task SaveAsync(LocationPoint point)
    {
        var db = await GetConnectionAsync();
        await db.InsertAsync(point);
    }

    /// <summary>Returns every recorded location, oldest first.</summary>
    public async Task<List<LocationPoint>> GetAllAsync()
    {
        var db = await GetConnectionAsync();
        return await db.Table<LocationPoint>()
                       .OrderBy(p => p.TimestampUtc)
                       .ToListAsync();
    }

    /// <summary>Number of stored locations.</summary>
    public async Task<int> CountAsync()
    {
        var db = await GetConnectionAsync();
        return await db.Table<LocationPoint>().CountAsync();
    }

    /// <summary>Deletes every stored location.</summary>
    public async Task ClearAsync()
    {
        var db = await GetConnectionAsync();
        await db.DeleteAllAsync<LocationPoint>();
    }
}
