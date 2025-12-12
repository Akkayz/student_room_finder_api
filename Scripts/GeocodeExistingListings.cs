using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.Services;

namespace student_room_finder_api.Scripts
{
    /// <summary>
    /// Script để geocode (lấy tọa độ) cho tất cả listings cũ chưa có latitude/longitude
    /// Chạy: dotnet run --project student_room_finder_api -- geocode-listings
    /// </summary>
    public class GeocodeExistingListings
    {
        public static async Task RunAsync(ApplicationDbContext context, IGeocodingService geocodingService)
        {
            Console.WriteLine("=== BẮT ĐẦU GEOCODING CÁC LISTINGS CŨ ===\n");

            // Lấy tất cả listings chưa có tọa độ
            var listingsWithoutCoords = await context.Listings
                .Where(l => l.DeletedAt == null 
                    && (l.Status == "published" || l.Status == "Available")
                    && (l.Latitude == null || l.Longitude == null))
                .ToListAsync();

            Console.WriteLine($"Tìm thấy {listingsWithoutCoords.Count} listings cần geocoding\n");

            if (listingsWithoutCoords.Count == 0)
            {
                Console.WriteLine("✅ Tất cả listings đã có tọa độ!");
                return;
            }

            int successCount = 0;
            int failCount = 0;

            foreach (var listing in listingsWithoutCoords)
            {
                try
                {
                    var fullAddress = $"{listing.Street}, {listing.Ward}, {listing.City}, Vietnam";
                    Console.WriteLine($"\n🔍 Geocoding: {listing.Title}");
                    Console.WriteLine($"   Địa chỉ: {fullAddress}");

                    var (lat, lng) = await geocodingService.GetCoordinatesAsync(fullAddress);

                    if (lat.HasValue && lng.HasValue)
                    {
                        listing.Latitude = lat;
                        listing.Longitude = lng;
                        listing.UpdatedAt = DateTime.UtcNow;
                        
                        await context.SaveChangesAsync();

                        Console.WriteLine($"   ✅ Thành công: ({lat}, {lng})");
                        successCount++;
                    }
                    else
                    {
                        Console.WriteLine($"   ❌ Không tìm thấy tọa độ");
                        failCount++;
                    }

                    // Delay để tránh rate limit (Nominatim yêu cầu max 1 request/giây)
                    await Task.Delay(1200);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"   ❌ Lỗi: {ex.Message}");
                    failCount++;
                }
            }

            Console.WriteLine("\n=== KẾT QUẢ ===");
            Console.WriteLine($"✅ Thành công: {successCount}");
            Console.WriteLine($"❌ Thất bại: {failCount}");
            Console.WriteLine($"📊 Tổng số: {listingsWithoutCoords.Count}");
        }
    }
}
