using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace student_room_finder_api.Services
{
    public class CloudinaryService : ICloudinaryService
    {
        private readonly Cloudinary _cloudinary;
        private readonly ILogger<CloudinaryService> _logger;

        public CloudinaryService(IConfiguration configuration, ILogger<CloudinaryService> logger)
        {
            _logger = logger;

            var cloudName = configuration["Cloudinary:CloudName"];
            var apiKey = configuration["Cloudinary:ApiKey"];
            var apiSecret = configuration["Cloudinary:ApiSecret"];

            if (string.IsNullOrEmpty(cloudName) || string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(apiSecret))
            {
                _logger.LogWarning("Cloudinary configuration is missing. Image upload will not work.");
            }

            var account = new Account(cloudName, apiKey, apiSecret);
            _cloudinary = new Cloudinary(account);
        }

        public async Task<ImageUploadResult> UploadImageAsync(Stream imageStream, string fileName, string folder = "listings", int? width = 1200, int? height = 800, string crop = "limit")
        {
            try
            {
                var uploadParams = new ImageUploadParams()
                {
                    File = new FileDescription(fileName, imageStream),
                    Folder = folder,
                    PublicId = $"{folder}/{Guid.NewGuid()}",
                    Transformation = new Transformation()
                        .Width(width ?? 1200)
                        .Height(height ?? 800)
                        .Crop(crop)
                        .Quality("auto")
                        .FetchFormat("auto")
                };

                var result = await _cloudinary.UploadAsync(uploadParams);
                
                if (result.StatusCode == System.Net.HttpStatusCode.OK)
                {
                    _logger.LogInformation("Image uploaded successfully: {PublicId}", result.PublicId);
                    return result;
                }
                else
                {
                    _logger.LogError("Failed to upload image: {Error}", result.Error?.Message);
                    throw new Exception($"Upload failed: {result.Error?.Message}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading image: {FileName}", fileName);
                throw;
            }
        }

        public async Task<DeletionResult> DeleteImageAsync(string publicId)
        {
            try
            {
                var deleteParams = new DeletionParams(publicId);
                var result = await _cloudinary.DestroyAsync(deleteParams);
                
                _logger.LogInformation("Image deletion result: {Result}", result.Result);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting image: {PublicId}", publicId);
                throw;
            }
        }

        public string GetImageUrl(string publicId, int? width = null, int? height = null, string? crop = null)
        {
            try
            {
                var transformation = new Transformation();

                if (width.HasValue)
                    transformation = transformation.Width(width.Value);

                if (height.HasValue)
                    transformation = transformation.Height(height.Value);

                if (!string.IsNullOrEmpty(crop))
                    transformation = transformation.Crop(crop);

                transformation = transformation.Quality("auto").FetchFormat("auto");

                var url = _cloudinary.Api.UrlImgUp.Transform(transformation).BuildUrl(publicId);
                return url;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating image URL for: {PublicId}", publicId);
                return string.Empty;
            }
        }
    }
}
