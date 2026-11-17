using KhoHang.Web.Data;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>Dữ liệu cho các ô chọn (dropdown) trên form.</summary>
public class LookupService(AppDbContext db, WarehouseAccess access)
{
    /// <summary>Kho đang dùng mà người dùng được giao (all = true: mọi kho, dùng cho ô "kho đến" khi chuyển kho).</summary>
    public async Task<List<SelectListItem>> WarehousesAsync(bool all = false)
    {
        var allowed = all ? null : await access.AllowedAsync();
        return (await db.Warehouses.Where(w => w.IsActive && (allowed == null || allowed.Contains(w.Id))).OrderBy(w => w.Code)
                .Select(w => new { w.Id, w.Code, w.Name }).ToListAsync())
            .Select(w => new SelectListItem($"{w.Code} - {w.Name}", w.Id.ToString()))
            .ToList();
    }

    public async Task<List<SelectListItem>> SuppliersAsync() =>
        (await db.Suppliers.Where(s => s.IsActive).OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Code, s.Name }).ToListAsync())
        .Select(s => new SelectListItem($"{s.Code} - {s.Name}", s.Id.ToString()))
        .ToList();

    public async Task<List<SelectListItem>> CustomersAsync() =>
        (await db.Customers.Where(c => c.IsActive).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Code, c.Name }).ToListAsync())
        .Select(c => new SelectListItem($"{c.Code} - {c.Name}", c.Id.ToString()))
        .ToList();

    public async Task<List<SelectListItem>> CategoriesAsync(int? excludeId = null) =>
        (await db.Categories.Where(c => excludeId == null || c.Id != excludeId).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).ToListAsync())
        .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
        .ToList();

    public async Task<List<SelectListItem>> UnitsAsync() =>
        (await db.Units.OrderBy(u => u.Name).Select(u => new { u.Id, u.Name }).ToListAsync())
        .Select(u => new SelectListItem(u.Name, u.Id.ToString()))
        .ToList();

    public Task<List<ProductOption>> ProductOptionsAsync() =>
        db.Products.Where(p => p.IsActive).OrderBy(p => p.Sku)
            .Select(p => new ProductOption(p.Id, p.Sku, p.Barcode, p.Name, p.Unit!.Name, p.TrackLot, p.TrackExpiry))
            .ToListAsync();

    /// <summary>Đơn vị quy đổi theo mặt hàng (không gồm đơn vị cơ bản), dùng cho ô chọn đơn vị trên dòng phiếu.</summary>
    public async Task<Dictionary<int, List<UnitOption>>> ProductUnitsAsync() =>
        (await db.ProductUnits.Where(u => u.Product!.IsActive).OrderBy(u => u.ConversionRate)
            .Select(u => new { u.ProductId, u.UnitId, u.Unit!.Name, u.ConversionRate, u.Barcode }).ToListAsync())
        .GroupBy(u => u.ProductId)
        .ToDictionary(g => g.Key, g => g.Select(u => new UnitOption(u.UnitId, u.Name, u.ConversionRate, u.Barcode)).ToList());

    /// <summary>
    /// Hệ số quy đổi đơn vị của các dòng phiếu, lấy từ danh mục (không tin giá trị gửi từ trình duyệt).
    /// Trả về null nếu đơn vị không thuộc mặt hàng. Đơn vị cơ bản (hoặc bỏ trống) có hệ số 1.
    /// </summary>
    public async Task<Func<int, int?, (int? UnitId, decimal Rate)?>> UnitResolverAsync(IEnumerable<int> productIds)
    {
        var ids = productIds.Distinct().ToList();
        var baseUnits = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.UnitId);
        var units = await db.ProductUnits.Where(u => ids.Contains(u.ProductId))
            .ToDictionaryAsync(u => (u.ProductId, u.UnitId), u => u.ConversionRate);
        return (productId, unitId) =>
        {
            if (unitId == null || baseUnits.GetValueOrDefault(productId) == unitId) return (null, 1m);
            return units.TryGetValue((productId, unitId.Value), out var rate) ? (unitId, rate) : null;
        };
    }

    public Task<List<LocationOption>> LocationOptionsAsync() =>
        db.Locations.Where(l => l.IsActive).OrderBy(l => l.Code)
            .Select(l => new LocationOption(l.Id, l.WarehouseId, l.Code))
            .ToListAsync();
}
