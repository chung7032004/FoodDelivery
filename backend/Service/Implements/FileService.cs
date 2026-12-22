using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoodDelivery.Common;
using FoodDelivery.Service.Interfaces;
using Microsoft.Extensions.Logging;

namespace FoodDelivery.Service.Implementations;

public class FileService : IFileService
{
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxFileSizeBytes = 2 * 1024 * 1024;

    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<FileService> _logger;

    public FileService(
        IWebHostEnvironment webHostEnvironment,
        IConfiguration configuration,
        IHttpClientFactory httpClientFactory,
        ILogger<FileService> logger)
    {
        _environment = webHostEnvironment;
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<Result<string>> SaveFileAsync(IFormFile file, string folderName)
    {
        if (file == null || file.Length == 0)
            return Result<string>.Failure("FILE_INVALID", "File không hợp lệ hoặc trống");

        if (file.Length > MaxFileSizeBytes)
            return Result<string>.Failure("FILE_TOO_LARGE", "Dung lượng ảnh không vượt quá 2MB");

        var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(fileExtension))
            return Result<string>.Failure(
                "FILE_EXTENSION_NOT_ALLOWED",
                "Chỉ cho phép upload các định dạng: .jpg, .jpeg, .png, .webp");

        if (string.IsNullOrWhiteSpace(file.ContentType) || !file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return Result<string>.Failure("FILE_TYPE_INVALID", "File upload không phải là ảnh");

        var safeFolder = SanitizeFolderName(folderName);

        // Ưu tiên Cloudinary nếu đã cấu hình biến môi trường (lưu trữ bền vững cho Render/Cloud)
        if (IsCloudinaryConfigured(out var cloudName, out var apiKey, out var apiSecret))
        {
            var cloudResult = await UploadToCloudinaryAsync(file, safeFolder, cloudName, apiKey, apiSecret);
            if (cloudResult.IsSuccess)
                return cloudResult;

            _logger.LogError("Cloudinary upload failed: {Error}", cloudResult.Message);
            return cloudResult;
        }

        // Fallback về thư mục đĩa bền vững (Storage:UploadsRootPath) hoặc wwwroot/uploads (null-safe)
        var uploadsRoot = ResolveLocalUploadsRoot();
        var targetDirectory = Path.Combine(uploadsRoot, safeFolder);
        Directory.CreateDirectory(targetDirectory);

        var fileName = $"{Guid.NewGuid()}{fileExtension}";
        var fileNameWithPath = Path.Combine(targetDirectory, fileName);

        await using var stream = new FileStream(fileNameWithPath, FileMode.Create);
        await file.CopyToAsync(stream);

        var fileUrl = $"/uploads/{safeFolder}/{fileName}";
        return Result<string>.Success(fileUrl);
    }

    public void DeleteFile(string fileUrl)
    {
        if (string.IsNullOrWhiteSpace(fileUrl)) return;
        if (!fileUrl.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase)) return;
        if (fileUrl.EndsWith("/default.png", StringComparison.OrdinalIgnoreCase)) return;

        var relativeUnderUploads = fileUrl["/uploads/".Length..].TrimStart('/');
        if (string.IsNullOrWhiteSpace(relativeUnderUploads) || relativeUnderUploads.Contains(".."))
            return;

        var uploadsRoot = Path.GetFullPath(ResolveLocalUploadsRoot());
        var fullPath = Path.GetFullPath(Path.Combine(uploadsRoot, relativeUnderUploads));

        if (!fullPath.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase))
            return;

        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }

    private string ResolveLocalUploadsRoot()
    {
        var configuredRoot = _configuration["Storage:UploadsRootPath"]?.Trim();
        if (!string.IsNullOrWhiteSpace(configuredRoot))
            return configuredRoot;

        var webRoot = string.IsNullOrWhiteSpace(_environment.WebRootPath)
            ? Path.Combine(_environment.ContentRootPath, "wwwroot")
            : _environment.WebRootPath;

        return Path.Combine(webRoot, "uploads");
    }

    private bool IsCloudinaryConfigured(out string cloudName, out string apiKey, out string apiSecret)
    {
        cloudName = _configuration["Cloudinary:CloudName"]?.Trim() ?? string.Empty;
        apiKey = _configuration["Cloudinary:ApiKey"]?.Trim() ?? string.Empty;
        apiSecret = _configuration["Cloudinary:ApiSecret"]?.Trim() ?? string.Empty;

        return !string.IsNullOrWhiteSpace(cloudName)
            && !string.IsNullOrWhiteSpace(apiKey)
            && !string.IsNullOrWhiteSpace(apiSecret);
    }

    private async Task<Result<string>> UploadToCloudinaryAsync(
        IFormFile file,
        string folderName,
        string cloudName,
        string apiKey,
        string apiSecret)
    {
        try
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            var cloudFolder = $"fooddelivery/{folderName}";
            var toSign = $"folder={cloudFolder}&timestamp={timestamp}{apiSecret}";
            var signature = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(toSign))).ToLowerInvariant();

            using var content = new MultipartFormDataContent();
            await using var fileStream = file.OpenReadStream();
            using var fileContent = new StreamContent(fileStream);
            fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(file.ContentType);

            content.Add(fileContent, "file", file.FileName);
            content.Add(new StringContent(apiKey), "api_key");
            content.Add(new StringContent(timestamp), "timestamp");
            content.Add(new StringContent(cloudFolder), "folder");
            content.Add(new StringContent(signature), "signature");

            var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);

            var endpoint = $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(cloudName)}/image/upload";
            using var response = await client.PostAsync(endpoint, content);
            var body = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
            {
                return Result<string>.Failure(
                    "CLOUDINARY_UPLOAD_FAILED",
                    $"Không thể tải ảnh lên Cloudinary ({(int)response.StatusCode}).");
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("secure_url", out var secureUrlProp))
            {
                var secureUrl = secureUrlProp.GetString();
                if (!string.IsNullOrWhiteSpace(secureUrl))
                    return Result<string>.Success(secureUrl);
            }

            return Result<string>.Failure("CLOUDINARY_INVALID_RESPONSE", "Cloudinary không trả về đường dẫn ảnh hợp lệ.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error while uploading image to Cloudinary.");
            return Result<string>.Failure("CLOUDINARY_UPLOAD_ERROR", "Lỗi kết nối khi tải ảnh lên dịch vụ lưu trữ.");
        }
    }

    private static string SanitizeFolderName(string folderName)
    {
        var cleaned = (folderName ?? "misc").Trim().Replace('\\', '/').Trim('/');
        var parts = cleaned
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part != "." && part != "..")
            .ToArray();

        return parts.Length == 0 ? "misc" : string.Join('/', parts);
    }
}
