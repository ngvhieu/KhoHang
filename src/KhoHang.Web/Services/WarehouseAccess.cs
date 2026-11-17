using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>
/// Giới hạn thao tác theo kho được giao cho người dùng đang đăng nhập.
/// Quản trị hệ thống, và người dùng chưa được giao kho nào, thao tác được mọi kho.
/// </summary>
public class WarehouseAccess(AppDbContext db, IHttpContextAccessor http)
{
    private int[]? _allowed;
    private bool _loaded;

    /// <summary>Danh sách kho được phép; null = mọi kho.</summary>
    public async Task<int[]?> AllowedAsync()
    {
        if (_loaded) return _allowed;
        _loaded = true;

        var user = http.HttpContext?.User;
        if (user == null || user.IsInRole(Roles.Admin)) return _allowed = null;

        var userId = user.GetUserId();
        var ids = await db.UserWarehouses.Where(x => x.UserId == userId).Select(x => x.WarehouseId).ToArrayAsync();
        return _allowed = ids.Length == 0 ? null : ids;
    }

    public async Task<bool> CanAsync(int warehouseId)
    {
        var allowed = await AllowedAsync();
        return allowed == null || allowed.Contains(warehouseId);
    }

    /// <summary>Phiếu chuyển kho: xem được khi được giao kho đi hoặc kho đến.</summary>
    public async Task<bool> CanAnyAsync(params int[] warehouseIds)
    {
        var allowed = await AllowedAsync();
        return allowed == null || warehouseIds.Any(allowed.Contains);
    }
}
