using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using student_room_finder_api.Data;
using Microsoft.EntityFrameworkCore;

namespace student_room_finder_api.Services;

public class GeminiService
{
    private readonly IConfiguration _configuration;
    private readonly HttpClient _httpClient;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<GeminiService> _logger;
    private readonly string _apiKey;
    private readonly string _model;

    public GeminiService(
        IConfiguration configuration,
        HttpClient httpClient,
        ApplicationDbContext context,
        ILogger<GeminiService> logger)
    {
        _configuration = configuration;
        _httpClient = httpClient;
        _context = context;
        _logger = logger;
        _apiKey = configuration["Gemini:ApiKey"] ?? throw new InvalidOperationException("Gemini API Key not configured");
        _model = configuration["Gemini:Model"] ?? "gemini-2.0-flash-exp";
    }

    public async Task<string> SendMessageAsync(Guid sessionId, string userMessage)
    {
        try
        {
            // Load conversation history
            var messages = await _context.AiChatMessages
                .Where(m => m.SessionId == sessionId)
                .OrderBy(m => m.CreatedAt)
                .Take(15) // Last 15 messages for context
                .Select(m => new { m.Role, m.Content })
                .ToListAsync();

            // Build Gemini request
            var geminiRequest = new
            {
                contents = messages.Select(m => new
                {
                    role = m.Role == "assistant" ? "model" : "user",
                    parts = new[] { new { text = m.Content } }
                }).Concat(new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[] { new { text = userMessage } }
                    }
                }).ToList(),
                systemInstruction = new
                {
                    parts = new[]
                    {
                        new
                        {
                            text = @"Bạn là RoomFinder Assistant - trợ lý AI tìm phòng trọ.

QUY TẮC TRẢ LỜI:
✅ Trả lời NGẮN GỌN 1-2 CÂU
✅ Khi tìm được phòng: liệt kê TÊN + LINK của mỗi phòng
✅ Định dạng: 'Số thứ tự. Tên phòng - Giá - Link'
✅ KHÔNG mô tả chi tiết (diện tích, địa chỉ đầy đủ)

NHIỆM VỤ:
1. Hỏi nhu cầu: giá, địa điểm, diện tích
2. Dùng function search_listings để tìm phòng
3. Liệt kê kết quả với link để người dùng click vào

VÍ DỤ TRẢ LỜI TỐT:
'Tìm được 3 phòng ở Cầu Giấy giá 2-3 triệu:

1. Phòng trọ gần ĐH Quốc Gia - 2.5tr - http://localhost:4200/listings/123
2. Phòng full nội thất Dịch Vọng - 2.8tr - http://localhost:4200/listings/456
3. Phòng có ban công Trần Duy Hưng - 2.9tr - http://localhost:4200/listings/789

Click vào link để xem chi tiết, hình ảnh và liên hệ chủ trọ!'

QUAN TRỌNG: Luôn lấy URL từ kết quả search và hiển thị trong câu trả lời!"
                        }
                    }
                },
                tools = new[]
                {
                    new
                    {
                        functionDeclarations = new[]
                        {
                            new
                            {
                                name = "search_listings",
                                description = "Tìm kiếm danh sách phòng trọ theo tiêu chí",
                                parameters = new
                                {
                                    type = "object",
                                    properties = new Dictionary<string, object>
                                    {
                                        ["min_price"] = new { type = "number", description = "Giá tối thiểu (VNĐ)" },
                                        ["max_price"] = new { type = "number", description = "Giá tối đa (VNĐ)" },
                                        ["city"] = new { type = "string", description = "Thành phố" },
                                        ["district"] = new { type = "string", description = "Quận/Huyện" },
                                        ["min_area"] = new { type = "number", description = "Diện tích tối thiểu (m²)" },
                                        ["category"] = new { type = "string", description = "Loại phòng: Phòng trọ, Chung cư, v.v." }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent?key={_apiKey}";
            var content = new StringContent(JsonSerializer.Serialize(geminiRequest), Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(url, content);
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Gemini API error: {StatusCode} - {Content}", response.StatusCode, responseContent);
                return "Xin lỗi, tôi đang gặp sự cố. Vui lòng thử lại sau.";
            }

            var geminiResponse = JsonSerializer.Deserialize<GeminiResponse>(responseContent);
            var candidate = geminiResponse?.Candidates?.FirstOrDefault();

            if (candidate == null)
            {
                return "Xin lỗi, tôi không thể tạo phản hồi. Vui lòng thử lại.";
            }

            // Check for function calls
            var functionCall = candidate.Content?.Parts?.FirstOrDefault(p => p.FunctionCall != null)?.FunctionCall;
            
            if (functionCall != null && functionCall.Name == "search_listings")
            {
                // Execute function
                var searchResult = await SearchListingsAsync(functionCall.Args);
                
                // Send function response back to Gemini
                return await HandleFunctionResponseAsync(sessionId, userMessage, functionCall, searchResult);
            }

            // Regular text response
            var textResponse = candidate.Content?.Parts?.FirstOrDefault()?.Text;
            return textResponse ?? "Xin lỗi, tôi không hiểu câu hỏi của bạn.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SendMessageAsync");
            return "Xin lỗi, đã xảy ra lỗi. Vui lòng thử lại sau.";
        }
    }

    private async Task<string> SearchListingsAsync(Dictionary<string, JsonElement>? args)
    {
        if (args == null)
        {
            return JsonSerializer.Serialize(new { success = false, message = "Không có tham số tìm kiếm" });
        }

        var query = _context.Listings.Where(l => l.Status == "published");

        if (args.TryGetValue("min_price", out var minPrice))
        {
            query = query.Where(l => l.RentPrice >= (decimal)minPrice.GetDouble());
        }

        if (args.TryGetValue("max_price", out var maxPrice))
        {
            query = query.Where(l => l.RentPrice <= (decimal)maxPrice.GetDouble());
        }

        if (args.TryGetValue("city", out var city))
        {
            query = query.Where(l => EF.Functions.ILike(l.City, $"%{city.GetString()}%"));
        }

        if (args.TryGetValue("district", out var district))
        {
            query = query.Where(l => EF.Functions.ILike(l.Ward, $"%{district.GetString()}%"));
        }

        if (args.TryGetValue("min_area", out var minArea))
        {
            query = query.Where(l => l.Area >= (decimal)minArea.GetDouble());
        }

        if (args.TryGetValue("category", out var category))
        {
            query = query.Where(l => EF.Functions.ILike(l.Category!.Name, $"%{category.GetString()}%"));
        }

        var listings = await query
            .Include(l => l.Category)
            .Take(5)
            .Select(l => new
            {
                l.Id,
                l.Title,
                l.RentPrice,
                l.Area,
                City = l.City,
                Ward = l.Ward,
                Category = l.Category!.Name,
                Description = l.Description!.Length > 100 ? l.Description.Substring(0, 100) + "..." : l.Description,
                ImageUrl = l.ImageUrls != null && l.ImageUrls.Any() ? l.ImageUrls.FirstOrDefault() : null,
                Url = $"http://localhost:4200/listings/{l.Id}"
            })
            .ToListAsync();

        return JsonSerializer.Serialize(new
        {
            success = true,
            count = listings.Count,
            listings
        });
    }

    private async Task<string> HandleFunctionResponseAsync(
        Guid sessionId,
        string userMessage,
        FunctionCall functionCall,
        string searchResult)
    {
        try
        {
            // Load conversation history
            var messages = await _context.AiChatMessages
                .Where(m => m.SessionId == sessionId)
                .OrderBy(m => m.CreatedAt)
                .Take(15)
                .Select(m => new { m.Role, m.Content })
                .ToListAsync();

            // Build request with function response
            var geminiRequest = new
            {
                contents = messages.Select(m => new
                {
                    role = m.Role == "assistant" ? "model" : "user",
                    parts = new[] { new { text = m.Content } }
                })
                .Concat(new object[]
                {
                    new { role = "user", parts = new[] { new { text = userMessage } } },
                    new { role = "model", parts = new object[] { new { functionCall } } },
                    new { role = "user", parts = new object[] { new { functionResponse = new { name = functionCall.Name, response = new { content = searchResult } } } } }
                })
                .ToList()
            };

            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent?key={_apiKey}";
            var content = new StringContent(JsonSerializer.Serialize(geminiRequest), Encoding.UTF8, "application/json");

            var response = await _httpClient.PostAsync(url, content);
            var responseContent = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Gemini API error in function response: {StatusCode} - {Content}", response.StatusCode, responseContent);
                return "Đã tìm thấy một số phòng nhưng không thể tạo phản hồi. Vui lòng thử lại.";
            }

            var geminiResponse = JsonSerializer.Deserialize<GeminiResponse>(responseContent);
            var textResponse = geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;

            return textResponse ?? "Đã tìm thấy kết quả nhưng không thể hiển thị. Vui lòng thử lại.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling function response");
            return "Đã xảy ra lỗi khi xử lý kết quả tìm kiếm.";
        }
    }
}

// Gemini API Response Models
public class GeminiResponse
{
    [JsonPropertyName("candidates")]
    public List<Candidate>? Candidates { get; set; }
}

public class Candidate
{
    [JsonPropertyName("content")]
    public Content? Content { get; set; }
}

public class Content
{
    [JsonPropertyName("parts")]
    public List<Part>? Parts { get; set; }
}

public class Part
{
    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("functionCall")]
    public FunctionCall? FunctionCall { get; set; }
}

public class FunctionCall
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("args")]
    public Dictionary<string, JsonElement>? Args { get; set; }
}
