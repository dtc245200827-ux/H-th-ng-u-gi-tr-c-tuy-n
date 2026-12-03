namespace Auction.Shared.Data;

public static class DbPathHelper
{
    private static string? _cachedDbPath;
    private static readonly object _lock = new();

    public static string GetDatabasePath()
    {
        lock (_lock)
        {
            if (_cachedDbPath != null) return _cachedDbPath;

            // 1. Check environment variable
            var envPath = Environment.GetEnvironmentVariable("AUCTION_DB_PATH");
            if (!string.IsNullOrWhiteSpace(envPath))
            {
                var dir = Path.GetDirectoryName(envPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                _cachedDbPath = envPath;
                return _cachedDbPath;
            }

            // 2. Look for solution root by searching upwards for OnlineAuctionSystem.sln
            var dirInfo = new DirectoryInfo(AppContext.BaseDirectory);
            while (dirInfo != null)
            {
                if (File.Exists(Path.Combine(dirInfo.FullName, "OnlineAuctionSystem.sln")))
                {
                    _cachedDbPath = Path.Combine(dirInfo.FullName, "auction.db");
                    return _cachedDbPath;
                }
                dirInfo = dirInfo.Parent;
            }

            // 3. Fallback to AppData/OnlineAuctionSystem/auction.db
            var fallbackDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OnlineAuctionSystem"
            );
            Directory.CreateDirectory(fallbackDir);
            _cachedDbPath = Path.Combine(fallbackDir, "auction.db");
            return _cachedDbPath;
        }
    }

    public static string GetSqliteConnectionString()
    {
        var dbPath = GetDatabasePath();
        return $"Data Source={dbPath}";
    }
}
