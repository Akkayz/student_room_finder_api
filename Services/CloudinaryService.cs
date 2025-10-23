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

        public async Task<bool> DeleteImageByUrlAsync(string imageUrl)
        {
            try
            {
                // Extract public ID from Cloudinary URL
                // Example URL: https://res.cloudinary.com/your-cloud/image/upload/v1234567890/listings/abc123.jpg
                var publicId = ExtractPublicIdFromUrl(imageUrl);
                
                if (string.IsNullOrEmpty(publicId))
                {
                    _logger.LogWarning("Could not extract public ID from URL: {Url}", imageUrl);
                    return false;
                }

                var result = await DeleteImageAsync(publicId);
                
                if (result.Result == "ok" || result.Result == "not found")
                {
                    _logger.LogInformation("Successfully deleted image: {PublicId}", publicId);
                    return true;
                }
                else
                {
                    _logger.LogWarning("Failed to delete image {PublicId}: {Result}", publicId, result.Result);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting image by URL: {Url}", imageUrl);
                return false;
            }
        }

        private string ExtractPublicIdFromUrl(string imageUrl)
        {
            try
            {
                // Parse Cloudinary URL to extract public ID
                // URL format: https://res.cloudinary.com/{cloud_name}/image/upload/{version}/{folder}/{filename}
                var uri = new Uri(imageUrl);
                var segments = uri.AbsolutePath.Split('/');
                
                // Find the index of "upload" segment
                var uploadIndex = Array.IndexOf(segments, "upload");
                if (uploadIndex == -1 || uploadIndex >= segments.Length - 1)
                {
                    return string.Empty;
                }

                // Skip version number if present (starts with 'v')
                var startIndex = uploadIndex + 1;
                if (segments[startIndex].StartsWith("v") && long.TryParse(segments[startIndex].Substring(1), out _))
                {
                    startIndex++;
                }

                // Join remaining segments (folder/filename) and remove extension
                var pathParts = segments.Skip(startIndex).ToArray();
                var publicId = string.Join("/", pathParts);
                
                // Remove file extension
                var lastDotIndex = publicId.LastIndexOf('.');
                if (lastDotIndex > 0)
                {
                    publicId = publicId.Substring(0, lastDotIndex);
                }

                return publicId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error extracting public ID from URL: {Url}", imageUrl);
                return string.Empty;
            }
        }
    }
}
