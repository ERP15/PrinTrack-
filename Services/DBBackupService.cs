using System.Net.Http.Json;

namespace PrintTrack.Services
{
    public interface IDatabaseBackupService
    {
        Task<BackupResult> BackupDatabaseAsync();
    }

    public class DatabaseBackupService : IDatabaseBackupService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<DatabaseBackupService> _logger;
        private readonly IConfiguration _configuration;

        public DatabaseBackupService(HttpClient httpClient, ILogger<DatabaseBackupService> logger, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _logger = logger;
            _configuration = configuration;
        }

        public async Task<BackupResult> BackupDatabaseAsync()
        {
            try
            {
                var pythonApiUrl = _configuration["ForecastApi:BaseUrl"];
                var response = await _httpClient.PostAsJsonAsync(
                    $"{pythonApiUrl}backup-database",
                    new { }
                );

                if (response.IsSuccessStatusCode)
                {
                    var result = await response.Content.ReadFromJsonAsync<BackupResult>();
                    _logger.LogInformation($"Database backup successful: {result?.File}");
                    return result ?? new BackupResult
                    {
                        Success = false,
                        Error = "Backup service returned no result"
                    };
                }
                else
                {
                    _logger.LogError($"Backup failed with status code: {response.StatusCode}");
                    return new BackupResult
                    {
                        Success = false,
                        Error = "Backup service returned error"
                    };
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Backup exception: {ex.Message}");
                return new BackupResult
                {
                    Success = false,
                    Error = ex.Message
                };
            }
        }
    }

    public class BackupResult
    {
        public bool Success { get; set; }
        public string? File { get; set; }
        public string? Timestamp { get; set; }
        public string? Error { get; set; }
    }
}