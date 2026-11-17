using KhoHang.Web.Data;
using KhoHang.Web.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Services;

/// <summary>Dữ liệu cho các ô chọn (dropdown) trên form.</summary>
public class LookupService(AppDbContext db)
{
    public async Task<List<SelectListItem>> WarehousesAsync() =>
        (await db.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Code)
            .Select(w => new { w.Id, w.Code, w.Name }).ToListAsync())
        .Select(w => new SelectListItem($"{w.Code} - {w.Name}", w.Id.ToString()))
        .ToList();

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

    public Task<List<LocationOption>> LocationOptionsAsync() =>
        db.Locations.Where(l => l.IsActive).OrderBy(l => l.Code)
            .Select(l => new LocationOption(l.Id, l.WarehouseId, l.Code))
            .ToListAsync();
}
