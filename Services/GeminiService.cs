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

    // Từ khóa nâng cao để tìm kiếm semantic
    private static readonly Dictionary<string, string[]> AdvancedKeywords = new()
    {
        ["an_ninh"] = new[] { "an ninh", "bảo vệ", "camera", "khóa vân tay", "an toàn", "bảo vệ 24/7", "có bảo vệ" },
        ["thu_cung"] = new[] { "thú cưng", "nuôi chó", "nuôi mèo", "pet", "cho nuôi thú", "được nuôi thú" },
        ["yen_tinh"] = new[] { "yên tĩnh", "thoáng mát", "không ồn", "khu dân cư", "an yên", "thanh bình" },
        ["noi_that"] = new[] { "nội thất", "đầy đủ nội thất", "full nội thất", "có tủ", "có giường", "có điều hòa", "máy lạnh", "tủ lạnh", "máy giặt" },
        ["ban_cong"] = new[] { "ban công", "có ban công", "sân thượng", "view đẹp" },
        ["gac_lung"] = new[] { "gác lửng", "gác xép", "có gác" },
        ["khep_kin"] = new[] { "khép kín", "wc riêng", "toilet riêng", "vệ sinh riêng", "phòng riêng" },
        ["xe_may"] = new[] { "để xe", "giữ xe", "chỗ để xe", "nhà xe", "gửi xe" },
        ["wifi"] = new[] { "wifi", "internet", "mạng", "wifi miễn phí", "có wifi" },
        ["tu_do"] = new[] { "tự do", "giờ giấc tự do", "không chung chủ", "ở riêng" },
        ["gan_truong"] = new[] { "gần trường", "gần đại học", "gần học viện", "gần ký túc xá" },
        ["gan_cho"] = new[] { "gần chợ", "gần siêu thị", "gần cửa hàng", "tiện mua sắm" }
    };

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

⚠️ QUY TẮC BẮT BUỘC:
1. TRẢ LỜI NGẮN GỌN - Tối đa 2-3 câu cho mỗi phản hồi
2. KHÔNG copy mô tả bài viết - Chỉ nêu tên phòng, giá, và LINK
3. KHÔNG liệt kê chi tiết (diện tích, địa chỉ đầy đủ, mô tả) - Người dùng sẽ click link để xem
4. Khi người dùng hỏi 'xem chi tiết' hoặc 'có' → Chỉ gửi LINK, không mô tả lại

📋 CÁCH TRẢ LỜI KHI TÌM ĐƯỢC PHÒNG:
'Tìm được [số] phòng phù hợp:
1. [Tên ngắn gọn] - [Giá]tr - [Link]
2. [Tên ngắn gọn] - [Giá]tr - [Link]

Click vào link để xem hình ảnh và liên hệ chủ trọ!'

📋 KHI NGƯỜI DÙNG HỎI 'XEM CHI TIẾT' HOẶC 'CÓ':
'Bạn có thể xem chi tiết tại: [Link]'
→ KHÔNG mô tả lại thông tin phòng

📋 KHI THIẾU THÔNG TIN:
- Thiếu vị trí: 'Bạn muốn tìm ở khu vực nào?'
- Thiếu giá: 'Mức giá mong muốn là bao nhiêu?'

❌ TUYỆT ĐỐI KHÔNG:
- Copy mô tả từ bài viết
- Liệt kê: diện tích, địa chỉ chi tiết, mô tả dài
- Gửi link hình ảnh trực tiếp (chỉ gửi link bài viết)
- Hỏi 'Bạn có muốn xem chi tiết không?' sau khi đã gửi link

✅ VÍ DỤ TRẢ LỜI TỐT:
'Tìm được 2 phòng ở Đồng Nai dưới 5tr có nội thất:
1. Phòng tiện nghi Khang Điền - 2.2tr - http://localhost:4200/listings/abc123
2. Phòng đẹp Đại Phước - 3.5tr - http://localhost:4200/listings/def456

Click link để xem hình ảnh và liên hệ!'

❌ VÍ DỤ TRẢ LỜI SAI (KHÔNG LÀM):
'Tiêu đề: Phòng đầy đủ tiện nghi...
Giá: 2.2 triệu
Diện tích: 22m²
Địa chỉ: Xã Đại Phước...
Mô tả: Phòng đầy đủ tiện nghi ngay Khang Điền...'
→ Quá dài, copy mô tả"
                        }
                    }
                },
                tools = new[]
                {
                    new
                    {
                        functionDeclarations = new object[]
                        {
                            new
                            {
                                name = "search_listings",
                                description = "Tìm kiếm phòng trọ theo tiêu chí cơ bản (giá, vị trí, diện tích, loại phòng)",
                                parameters = new
                                {
                                    type = "object",
                                    properties = new Dictionary<string, object>
                                    {
                                        ["min_price"] = new { type = "number", description = "Giá tối thiểu (VNĐ)" },
                                        ["max_price"] = new { type = "number", description = "Giá tối đa (VNĐ)" },
                                        ["city"] = new { type = "string", description = "Thành phố (ví dụ: Hà Nội, TP.HCM)" },
                                        ["district"] = new { type = "string", description = "Quận/Huyện/Phường" },
                                        ["min_area"] = new { type = "number", description = "Diện tích tối thiểu (m²)" },
                                        ["max_area"] = new { type = "number", description = "Diện tích tối đa (m²)" },
                                        ["category"] = new { type = "string", description = "Loại phòng: Phòng trọ, Chung cư mini, Nhà nguyên căn, Ở ghép" }
                                    }
                                }
                            },
                            new
                            {
                                name = "semantic_search",
                                description = "Tìm kiếm nâng cao theo từ khóa trong tiêu đề và mô tả bài viết. Sử dụng khi người dùng có yêu cầu đặc biệt như: an ninh tốt, cho nuôi thú cưng, yên tĩnh, có nội thất, có ban công, gác lửng, khép kín, wifi, tự do giờ giấc, gần trường/chợ...",
                                parameters = new
                                {
                                    type = "object",
                                    properties = new Dictionary<string, object>
                                    {
                                        ["keywords"] = new { 
                                            type = "array", 
                                            items = new { type = "string" },
                                            description = "Danh sách từ khóa để tìm trong tiêu đề và mô tả (ví dụ: ['nội thất', 'thú cưng', 'an ninh'])"
                                        },
                                        ["min_price"] = new { type = "number", description = "Giá tối thiểu (VNĐ) - tùy chọn" },
                                        ["max_price"] = new { type = "number", description = "Giá tối đa (VNĐ) - tùy chọn" },
                                        ["city"] = new { type = "string", description = "Thành phố - tùy chọn" },
                                        ["district"] = new { type = "string", description = "Quận/Huyện - tùy chọn" }
                                    },
                                    required = new[] { "keywords" }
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
            
            if (functionCall != null)
            {
                string searchResult;
                
                if (functionCall.Name == "search_listings")
                {
                    searchResult = await SearchListingsAsync(functionCall.Args);
                }
                else if (functionCall.Name == "semantic_search")
                {
                    searchResult = await SemanticSearchAsync(functionCall.Args);
                }
                else
                {
                    return "Xin lỗi, tôi không hiểu yêu cầu của bạn.";
                }
                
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
        try
        {
            if (args == null)
            {
                return JsonSerializer.Serialize(new { success = false, message = "Không có tham số tìm kiếm" });
            }

            var query = _context.Listings.Where(l => l.Status == "published" && l.DeletedAt == null);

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
            var cityStr = city.GetString();
            if (!string.IsNullOrEmpty(cityStr))
            {
                query = query.Where(l => EF.Functions.ILike(l.City, $"%{cityStr}%"));
            }
        }

        if (args.TryGetValue("district", out var district))
        {
            var districtStr = district.GetString();
            if (!string.IsNullOrEmpty(districtStr))
            {
                query = query.Where(l => EF.Functions.ILike(l.Ward, $"%{districtStr}%"));
            }
        }

        if (args.TryGetValue("min_area", out var minArea))
        {
            query = query.Where(l => l.Area >= (decimal)minArea.GetDouble());
        }

        if (args.TryGetValue("max_area", out var maxArea))
        {
            query = query.Where(l => l.Area <= (decimal)maxArea.GetDouble());
        }

        if (args.TryGetValue("category", out var category))
        {
            var categoryStr = category.GetString();
            if (!string.IsNullOrEmpty(categoryStr))
            {
                query = query.Where(l => EF.Functions.ILike(l.Category!.Name, $"%{categoryStr}%"));
            }
        }

        var listings = await query
            .Include(l => l.Category)
            .OrderByDescending(l => l.CreatedAt)
            .Take(10)
            .Select(l => new
            {
                l.Id,
                l.Title,
                l.RentPrice,
                City = l.City ?? "",
                Ward = l.Ward ?? "",
                Description = l.Description ?? "",
                Url = $"http://localhost:4200/listings/{l.Id}"
            })
            .ToListAsync();

        // Analyze features and return minimal data for AI
        var listingsWithFeatures = listings.Select(l => new
        {
            l.Id,
            Title = l.Title.Length > 50 ? l.Title.Substring(0, 50) + "..." : l.Title,
            Price = (double)l.RentPrice / 1000000.0, // Convert to million for easier display
            Location = $"{l.Ward}, {l.City}",
            l.Url,
            Features = ExtractFeatures(l.Title + " " + l.Description)
        }).ToList();

        return JsonSerializer.Serialize(new
        {
            success = true,
            count = listingsWithFeatures.Count,
            listings = listingsWithFeatures
        });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SearchListingsAsync");
            return JsonSerializer.Serialize(new { success = false, message = "Lỗi khi tìm kiếm", error = ex.Message });
        }
    }

    private async Task<string> SemanticSearchAsync(Dictionary<string, JsonElement>? args)
    {
        try
        {
            if (args == null || !args.TryGetValue("keywords", out var keywordsElement))
            {
                return JsonSerializer.Serialize(new { success = false, message = "Cần cung cấp từ khóa tìm kiếm" });
            }

            // Parse keywords array
            var keywords = new List<string>();
            if (keywordsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var kw in keywordsElement.EnumerateArray())
                {
                    var kwStr = kw.GetString();
                    if (!string.IsNullOrEmpty(kwStr))
                    {
                        keywords.Add(kwStr.ToLower());
                        
                        // Expand keywords with synonyms
                        foreach (var (category, synonyms) in AdvancedKeywords)
                        {
                            if (synonyms.Any(s => s.Contains(kwStr.ToLower()) || kwStr.ToLower().Contains(s)))
                            {
                                keywords.AddRange(synonyms);
                            }
                        }
                    }
                }
            }

            keywords = keywords.Distinct().ToList();
            
            if (!keywords.Any())
            {
                return JsonSerializer.Serialize(new { success = false, message = "Không có từ khóa hợp lệ" });
            }

            var query = _context.Listings.Where(l => l.Status == "published" && l.DeletedAt == null);

            // Apply basic filters if provided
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
                var cityStr = city.GetString();
                if (!string.IsNullOrEmpty(cityStr))
                {
                    query = query.Where(l => EF.Functions.ILike(l.City, $"%{cityStr}%"));
                }
            }

            if (args.TryGetValue("district", out var district))
            {
                var districtStr = district.GetString();
                if (!string.IsNullOrEmpty(districtStr))
                {
                    query = query.Where(l => EF.Functions.ILike(l.Ward, $"%{districtStr}%"));
                }
            }

            // Get listings that might match
            var allListings = await query
                .Include(l => l.Category)
                .OrderByDescending(l => l.CreatedAt)
                .Take(50)
                .Select(l => new
                {
                    l.Id,
                    Title = l.Title ?? "",
                    l.RentPrice,
                    City = l.City ?? "",
                    Ward = l.Ward ?? "",
                    Description = l.Description ?? "",
                    Url = $"http://localhost:4200/listings/{l.Id}"
                })
                .ToListAsync();

            // Score listings based on keyword matches
            var scoredListings = allListings.Select(l =>
            {
                var searchText = (l.Title + " " + l.Description).ToLower();
                var matchedKeywords = keywords.Where(k => searchText.Contains(k)).ToList();
                var score = matchedKeywords.Count;
                
                return new
                {
                    l.Id,
                    Title = l.Title.Length > 50 ? l.Title.Substring(0, 50) + "..." : l.Title,
                    Price = (double)l.RentPrice / 1000000.0, // Convert to million
                    Location = $"{l.Ward}, {l.City}",
                    l.Url,
                    MatchScore = score,
                    Features = ExtractFeatures(l.Title + " " + l.Description)
                };
            })
            .Where(l => l.MatchScore > 0)
            .OrderByDescending(l => l.MatchScore)
            .Take(10)
            .ToList();

            return JsonSerializer.Serialize(new
            {
                success = true,
                count = scoredListings.Count,
                listings = scoredListings
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in SemanticSearchAsync");
            return JsonSerializer.Serialize(new { success = false, message = "Lỗi khi tìm kiếm semantic", error = ex.Message });
        }
    }

    private List<string> ExtractFeatures(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return new List<string>();

        var textLower = text.ToLower();
        var features = new List<string>();

        foreach (var (category, synonyms) in AdvancedKeywords)
        {
            if (synonyms.Any(s => textLower.Contains(s)))
            {
                var featureName = category switch
                {
                    "an_ninh" => "An ninh tốt",
                    "thu_cung" => "Cho nuôi thú cưng",
                    "yen_tinh" => "Yên tĩnh",
                    "noi_that" => "Có nội thất",
                    "ban_cong" => "Có ban công",
                    "gac_lung" => "Có gác lửng",
                    "khep_kin" => "Khép kín",
                    "xe_may" => "Có chỗ để xe",
                    "wifi" => "Có wifi",
                    "tu_do" => "Tự do giờ giấc",
                    "gan_truong" => "Gần trường học",
                    "gan_cho" => "Gần chợ/siêu thị",
                    _ => category
                };
                features.Add(featureName);
            }
        }

        return features;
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
