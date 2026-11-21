using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace PrintTrack.Services
{
    public interface IPythonApiClient
    {
        Task<string> CallForecastAsync(object data);
        Task<string> BackupDatabaseAsync();
    }

    public class PythonApiClient : IPythonApiClient
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<PythonApiClient> _logger;
        private string _cachedToken;
        private DateTime _tokenExpiry;

        private readonly string _pythonApiUrl;
        private readonly string _apiKey;

        public PythonApiClient(HttpClient httpClient, IConfiguration configuration, ILogger<PythonApiClient> logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;

            _pythonApiUrl = configuration["ForecastApi:BaseUrl"];
            _apiKey = configuration["ForecastApi:ApiKey"];
        }

        private async Task<string> GetTokenAsync()
        {
            // Return cached token if still valid
            if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpiry.AddMinutes(-5))
            {
                return _cachedToken;
            }

            try
            {
                var requestBody = new { api_key = _apiKey };
                var content = new StringContent(
                    JsonSerializer.Serialize(requestBody),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await _httpClient.PostAsync(
                    $"{_pythonApiUrl}auth/token",
                    content
                );

                response.EnsureSuccessStatusCode();

                var jsonResponse = await response.Content.ReadAsStringAsync();
                using var jsonDocument = JsonDocument.Parse(jsonResponse);

                _cachedToken = jsonDocument.RootElement
                    .GetProperty("token")
                    .GetString();

                var expiresIn = jsonDocument.RootElement
                    .GetProperty("expires_in")
                    .GetInt32();

                _tokenExpiry = DateTime.UtcNow.AddSeconds(expiresIn);

                _logger.LogInformation("Successfully obtained JWT token from Python API");
                return _cachedToken;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to generate token from Python API");
                throw new Exception("Failed to authenticate with Python API", ex);
            }
        }

        public async Task<string> CallForecastAsync(object data)
        {
            try
            {
                var token = await GetTokenAsync();

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_pythonApiUrl}forecast"
                )
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(data),
                        Encoding.UTF8,
                        "application/json"
                    )
                };

                request.Headers.Add("Authorization", $"Bearer {token}");

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var result = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Forecast API call successful");
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Forecast API call failed");
                throw new Exception("Failed to call forecast API", ex);
            }
        }

        public async Task<string> BackupDatabaseAsync()
        {
            try
            {
                var token = await GetTokenAsync();

                var request = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"{_pythonApiUrl}backup-database"
                );

                request.Headers.Add("Authorization", $"Bearer {token}");

                var response = await _httpClient.SendAsync(request);
                response.EnsureSuccessStatusCode();

                var result = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Database backup API call successful");
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Database backup API call failed");
                throw new Exception("Failed to call backup API", ex);
            }
        }
    }
}