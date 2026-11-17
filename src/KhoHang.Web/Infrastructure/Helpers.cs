using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KhoHang.Web.Models;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Infrastructure;

/// <summary>Lỗi nghiệp vụ: thông báo được hiển thị nguyên văn cho người dùng.</summary>
public class BusinessException(string message) : Exception(message) { }

public static class Passwords
{
    private static readonly PasswordHasher<AppUser> Hasher = new();

    public static string Hash(AppUser user, string password) => Hasher.HashPassword(user, password);

    public static bool Verify(AppUser user, string password) =>
        Hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
}

public static class ClaimsPrincipalExtensions
{
    public const string FullNameClaim = "FullName";

    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0", CultureInfo.InvariantCulture);

    public static string GetFullName(this ClaimsPrincipal user) =>
        user.FindFirstValue(FullNameClaim) ?? user.Identity?.Name ?? "";

    public static bool IsInAnyRole(this ClaimsPrincipal user, string rolesCsv) =>
        rolesCsv.Split(',').Any(user.IsInRole);
}

public static class EnumExtensions
{
    public static string GetDisplayName(this Enum value)
    {
        var member = value.GetType().GetMember(value.ToString()).FirstOrDefault();
        return member?.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();
    }
}

/// <summary>Định dạng số, ngày theo kiểu Việt Nam để hiển thị (dữ liệu nhập vẫn dùng dấu chấm thập phân).</summary>
public static class Fmt
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string Num(decimal value) => value.ToString("#,##0.####", Vi);

    public static string Num(decimal? value) => value.HasValue ? Num(value.Value) : "";

    public static string Money(decimal value) => value.ToString("#,##0", Vi);

    public static string Date(DateTime? value) => value?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

    public static string DateTimeLocal(DateTime? utc) =>
        utc.HasValue ? utc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "";

    /// <summary>Giá trị cho thẻ input type=number.</summary>
    public static string Input(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    public static string Input(decimal? value) => value.HasValue ? Input(value.Value) : "";

    /// <summary>Giá trị cho thẻ input type=date.</summary>
    public static string InputDate(DateTime? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    public static IHtmlContent StatusBadge(DocStatus status)
    {
        var css = status switch
        {
            DocStatus.Draft => "status-draft",
            DocStatus.Pending => "status-pending",
            DocStatus.Approved => "status-approved",
            DocStatus.InTransit => "status-transit",
            DocStatus.Posted => "status-done",
            _ => "status-cancelled"
        };
        return Pill(css, status.GetDisplayName());
    }

    public static IHtmlContent StatusBadge(CountStatus status)
    {
        var css = status switch
        {
            CountStatus.Counting => "status-counting",
            CountStatus.Pending => "status-pending",
            CountStatus.Completed => "status-done",
            _ => "status-cancelled"
        };
        return Pill(css, status.GetDisplayName());
    }

    private static IHtmlContent Pill(string css, string text) =>
        new HtmlString($"<span class=\"status-pill {css}\">{HtmlEncoder.Default.Encode(text)}</span>");

    /// <summary>Chữ cái đầu của họ tên (ảnh đại diện).</summary>
    public static string Initials(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[^2][..1] + parts[^1][..1]).ToUpperInvariant()
        };
    }

    /// <summary>Đường dẫn tới chứng từ gốc của một dòng sổ cái.</summary>
    public static (string Controller, string Action) RefRoute(string refType) => refType switch
    {
        "GR" => ("GoodsReceipts", "Details"),
        "GI" => ("GoodsIssues", "Details"),
        "TR" => ("StockTransfers", "Details"),
        "ADJ" => ("StockAdjustments", "Details"),
        _ => ("Home", "Index")
    };
}

public interface IPagedList
{
    int Page { get; }
    int PageSize { get; }
    int Total { get; }
    int TotalPages { get; }
}

public class PagedList<T>(List<T> items, int page, int pageSize, int total) : IPagedList
{
    public List<T> Items { get; } = items;
    public int Page { get; } = page;
    public int PageSize { get; } = pageSize;
    public int Total { get; } = total;
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public static class QueryableExtensions
{
    public static async Task<PagedList<T>> ToPagedListAsync<T>(this IQueryable<T> query, int page, int pageSize = 20)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await query.CountAsync();
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedList<T>(items, page, pageSize, total);
    }
}
