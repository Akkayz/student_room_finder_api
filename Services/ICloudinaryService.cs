using CloudinaryDotNet.Actions;

namespace student_room_finder_api.Services
{
    public interface ICloudinaryService
    {
        Task<ImageUploadResult> UploadImageAsync(Stream imageStream, string fileName, string folder = "listings", int? width = 1200, int? height = 800, string crop = "limit");
        Task<DeletionResult> DeleteImageAsync(string publicId);
        Task<bool> DeleteImageByUrlAsync(string imageUrl);
        string GetImageUrl(string publicId, int? width = null, int? height = null, string? crop = null);
    }
}
