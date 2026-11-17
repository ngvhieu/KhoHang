using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class ProductsController(AppDbContext db, LookupService lookups) : Controller
{
    public async Task<IActionResult> Index(string? q, int? categoryId, bool showInactive = false, int page = 1)
    {
        var query = db.Products.Include(p => p.Category).Include(p => p.Unit).AsQueryable();

        if (!showInactive)
            query = query.Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim();
            query = query.Where(p => p.Sku.Contains(k) || p.Name.Contains(k) || (p.Barcode != null && p.Barcode.Contains(k)));
        }
        if (categoryId != null)
            query = query.Where(p => p.CategoryId == categoryId);

        var paged = await query.OrderBy(p => p.Sku).ToPagedListAsync(page);

        // Tổng tồn theo mặt hàng trên trang hiện tại
        var ids = paged.Items.Select(p => p.Id).ToList();
        ViewBag.OnHand = await db.Inventory
            .Where(i => ids.Contains(i.ProductId))
            .GroupBy(i => i.ProductId)
            .Select(g => new { g.Key, Qty = g.Sum(i => i.QtyOnHand) })
            .ToDictionaryAsync(x => x.Key, x => x.Qty);

        ViewBag.Categories = await lookups.CategoriesAsync();
        ViewBag.Q = q;
        ViewBag.CategoryId = categoryId;
        ViewBag.ShowInactive = showInactive;
        return View(paged);
    }

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Create()
    {
        await LoadLookupsAsync();
        return View("Edit", new Product());
    }

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p == null) return NotFound();
        await LoadLookupsAsync(p.Id);
        return View(p);
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Save(Product model)
    {
        model.Sku = (model.Sku ?? "").Trim().ToUpperInvariant();
        model.Barcode = string.IsNullOrWhiteSpace(model.Barcode) ? null : model.Barcode.Trim();

        if (await db.Products.AnyAsync(p => p.Sku == model.Sku && p.Id != model.Id))
            ModelState.AddModelError(nameof(model.Sku), "Mã hàng đã tồn tại.");
        if (model.Barcode != null && (await db.Products.AnyAsync(p => p.Barcode == model.Barcode && p.Id != model.Id)
                                      || await db.ProductUnits.AnyAsync(u => u.Barcode == model.Barcode)))
            ModelState.AddModelError(nameof(model.Barcode), "Mã vạch đã được dùng cho mặt hàng hoặc đơn vị quy đổi khác.");
        if (model.Id != 0 && await db.ProductUnits.AnyAsync(u => u.ProductId == model.Id && u.UnitId == model.UnitId))
            ModelState.AddModelError(nameof(model.UnitId), "Đơn vị này đang là đơn vị quy đổi của mặt hàng; hãy xóa đơn vị quy đổi đó trước.");
        if (model.MaxStock != null && model.MaxStock < model.MinStock)
            ModelState.AddModelError(nameof(model.MaxStock), "Tồn tối đa phải lớn hơn hoặc bằng tồn tối thiểu.");

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync(model.Id);
            return View("Edit", model);
        }

        Product p;
        if (model.Id == 0)
        {
            p = new Product();
            db.Products.Add(p);
        }
        else
        {
            p = await db.Products.FindAsync(model.Id) ?? throw new BusinessException("Không tìm thấy mặt hàng.");
            // Không cho tắt quản lý lô khi đã có tồn theo lô
            if (p.TrackLot && !model.TrackLot && await db.Inventory.AnyAsync(i => i.ProductId == p.Id && i.LotId != null && i.QtyOnHand > 0))
            {
                ModelState.AddModelError(nameof(model.TrackLot), "Mặt hàng đang có tồn theo lô, không tắt được quản lý lô.");
                await LoadLookupsAsync(model.Id);
                return View("Edit", model);
            }
        }

        p.Sku = model.Sku;
        p.Barcode = model.Barcode;
        p.Name = model.Name.Trim();
        p.CategoryId = model.CategoryId;
        p.UnitId = model.UnitId;
        p.TrackLot = model.TrackLot;
        p.TrackExpiry = model.TrackExpiry;
        p.MinStock = model.MinStock;
        p.MaxStock = model.MaxStock;
        p.IsActive = model.IsActive;
        // AvgCost không sửa tay: chỉ thay đổi khi ghi sổ phiếu nhập

        await db.SaveChangesAsync();
        TempData["Success"] = $"Đã lưu mặt hàng {p.Sku}.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Thêm đơn vị quy đổi, ví dụ 1 thùng = 24 chai.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> AddUnit(int id, int unitId, decimal conversionRate, string? barcode)
    {
        var p = await db.Products.FindAsync(id);
        if (p == null) return NotFound();
        barcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();

        string? error = null;
        if (unitId == p.UnitId) error = "Đơn vị quy đổi phải khác đơn vị cơ bản.";
        else if (!await db.Units.AnyAsync(u => u.Id == unitId)) error = "Vui lòng chọn đơn vị.";
        else if (conversionRate <= 0 || conversionRate == 1) error = "Hệ số quy đổi phải lớn hơn 0 và khác 1.";
        else if (await db.ProductUnits.AnyAsync(u => u.ProductId == id && u.UnitId == unitId)) error = "Mặt hàng đã có đơn vị này.";
        else if (barcode != null && (await db.Products.AnyAsync(x => x.Barcode == barcode) || await db.ProductUnits.AnyAsync(u => u.Barcode == barcode)))
            error = "Mã vạch đã được dùng cho mặt hàng hoặc đơn vị quy đổi khác.";

        if (error != null)
            TempData["Error"] = error;
        else
        {
            db.ProductUnits.Add(new ProductUnit { ProductId = id, UnitId = unitId, ConversionRate = conversionRate, Barcode = barcode });
            await db.SaveChangesAsync();
            TempData["Success"] = "Đã thêm đơn vị quy đổi.";
        }
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Xóa đơn vị quy đổi. Phiếu cũ không bị ảnh hưởng vì mỗi dòng phiếu đã lưu hệ số tại lúc lập.</summary>
    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> RemoveUnit(int id, int productUnitId)
    {
        await db.ProductUnits.Where(u => u.Id == productUnitId && u.ProductId == id).ExecuteDeleteAsync();
        TempData["Success"] = "Đã xóa đơn vị quy đổi.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    private async Task LoadLookupsAsync(int productId = 0)
    {
        ViewBag.Categories = await lookups.CategoriesAsync();
        ViewBag.Units = await lookups.UnitsAsync();
        ViewBag.ProductUnits = productId == 0 ? new List<ProductUnit>()
            : await db.ProductUnits.Include(u => u.Unit).Where(u => u.ProductId == productId).OrderBy(u => u.ConversionRate).ToListAsync();
    }
}
