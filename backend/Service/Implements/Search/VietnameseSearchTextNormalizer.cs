using System.Globalization;
using System.Text;
using FoodDelivery.Service.Interfaces.ISearch;

namespace FoodDelivery.Service.Implements.Search;

/// <summary>
/// Chuẩn hóa tiếng Việt hoàn toàn độc lập với ICU/NLS (hoạt động chính xác cả khi bật InvariantGlobalization=true):
/// - Ánh xạ trực tiếp mọi nguyên âm có dấu tiếng Việt (dạng tổ hợp sẵn NFC) và đ/Đ sang ASCII không dấu
/// - Loại bỏ dấu thanh tách rời (NFD / NonSpacingMark từ bàn phím macOS/Safari)
/// - Chuyển chữ thường, thay dấu câu bằng khoảng trắng và gộp khoảng trắng thừa.
/// </summary>
public sealed class VietnameseSearchTextNormalizer : ISearchTextNormalizer
{
    public string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var trimmed = input.Trim();
        var builder = new StringBuilder(trimmed.Length);
        var previousWasSpace = true;

        foreach (var ch in trimmed)
        {
            if (IsCombiningMark(ch))
                continue;

            var mapped = FoldVietnameseChar(ch);

            if ((mapped >= 'a' && mapped <= 'z') || (mapped >= '0' && mapped <= '9'))
            {
                builder.Append(mapped);
                previousWasSpace = false;
            }
            else if (!previousWasSpace)
            {
                builder.Append(' ');
                previousWasSpace = true;
            }
        }

        if (builder.Length > 0 && builder[^1] == ' ')
            builder.Length--;

        return builder.ToString();
    }

    public IReadOnlyList<string> Tokenize(string? input)
    {
        var normalized = Normalize(input);
        if (string.IsNullOrEmpty(normalized))
            return Array.Empty<string>();

        return normalized
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsCombiningMark(char ch)
        => (ch >= '\u0300' && ch <= '\u036F')
           || CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark;

    private static char FoldVietnameseChar(char ch)
    {
        return ch switch
        {
            'a' or 'A' or
            'à' or 'á' or 'ả' or 'ã' or 'ạ' or
            'À' or 'Á' or 'Ả' or 'Ã' or 'Ạ' or
            'ă' or 'ằ' or 'ắ' or 'ẳ' or 'ẵ' or 'ặ' or
            'Ă' or 'Ằ' or 'Ắ' or 'Ẳ' or 'Ẵ' or 'Ặ' or
            'â' or 'ầ' or 'ấ' or 'ẩ' or 'ẫ' or 'ậ' or
            'Â' or 'Ầ' or 'Ấ' or 'Ẩ' or 'Ẫ' or 'Ậ' => 'a',

            'd' or 'D' or 'đ' or 'Đ' => 'd',

            'e' or 'E' or
            'è' or 'é' or 'ẻ' or 'ẽ' or 'ẹ' or
            'È' or 'É' or 'Ẻ' or 'Ẽ' or 'Ẹ' or
            'ê' or 'ề' or 'ế' or 'ể' or 'ễ' or 'ệ' or
            'Ê' or 'Ề' or 'Ế' or 'Ể' or 'Ễ' or 'Ệ' => 'e',

            'i' or 'I' or
            'ì' or 'í' or 'ỉ' or 'ĩ' or 'ị' or
            'Ì' or 'Í' or 'Ỉ' or 'Ĩ' or 'Ị' => 'i',

            'o' or 'O' or
            'ò' or 'ó' or 'ỏ' or 'õ' or 'ọ' or
            'Ò' or 'Ó' or 'Ỏ' or 'Õ' or 'Ọ' or
            'ô' or 'ồ' or 'ố' or 'ổ' or 'ỗ' or 'ộ' or
            'Ô' or 'Ồ' or 'Ố' or 'Ổ' or 'Ỗ' or 'Ộ' or
            'ơ' or 'ờ' or 'ớ' or 'ở' or 'ỡ' or 'ợ' or
            'Ơ' or 'Ờ' or 'Ớ' or 'Ở' or 'Ỡ' or 'Ợ' => 'o',

            'u' or 'U' or
            'ù' or 'ú' or 'ủ' or 'ũ' or 'ụ' or
            'Ù' or 'Ú' or 'Ủ' or 'Ũ' or 'Ụ' or
            'ư' or 'ừ' or 'ứ' or 'ử' or 'ữ' or 'ự' or
            'Ư' or 'Ừ' or 'Ứ' or 'Ử' or 'Ữ' or 'Ự' => 'u',

            'y' or 'Y' or
            'ỳ' or 'ý' or 'ỷ' or 'ỹ' or 'ỵ' or
            'Ỳ' or 'Ý' or 'Ỷ' or 'Ỹ' or 'Ỵ' => 'y',

            >= 'A' and <= 'Z' => (char)(ch + ('a' - 'A')),
            _ => ch
        };
    }
}
