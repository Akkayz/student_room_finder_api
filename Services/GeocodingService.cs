using System.Net.Http;
using System.Text.Json;

namespace student_room_finder_api.Services
{
    public interface IGeocodingService
    {
        Task<(decimal? latitude, decimal? longitude)> GetCoordinatesAsync(string address);
    }

    public class NominatimGeocodingService : IGeocodingService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<NominatimGeocodingService> _logger;

        public NominatimGeocodingService(HttpClient httpClient, ILogger<NominatimGeocodingService> logger)
        {
            _httpClient = httpClient;
            _logger = logger;
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "StudentRoomFinder/1.0");
        }

        public async Task<(decimal? latitude, decimal? longitude)> GetCoordinatesAsync(string address)
        {
            try
            {
                _logger.LogInformation("Geocoding address: {Address}", address);

                // Nominatim API (OpenStreetMap - miễn phí)
                var url = $"https://nominatim.openstreetmap.org/search?q={Uri.EscapeDataString(address)}&format=json&limit=1";
                
                var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync();
                var results = JsonSerializer.Deserialize<List<NominatimResult>>(content);

                if (results != null && results.Count > 0)
                {
                    var result = results[0];
                    var lat = decimal.Parse(result.lat);
                    var lon = decimal.Parse(result.lon);

                    _logger.LogInformation("Geocoding successful: ({Lat}, {Lon}) for {Address}", lat, lon, address);
                    return (lat, lon);
                }

                _logger.LogWarning("No geocoding results for address: {Address}", address);
                return (null, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error geocoding address: {Address}", ex.Message);
                return (null, null);
            }
        }

        private class NominatimResult
        {
            public string lat { get; set; } = string.Empty;
            public string lon { get; set; } = string.Empty;
            public string display_name { get; set; } = string.Empty;
        }
    }
}
