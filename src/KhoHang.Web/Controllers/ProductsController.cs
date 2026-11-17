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
        await LoadLookupsAsync();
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
        if (model.Barcode != null && await db.Products.AnyAsync(p => p.Barcode == model.Barcode && p.Id != model.Id))
            ModelState.AddModelError(nameof(model.Barcode), "Mã vạch đã được dùng cho mặt hàng khác.");
        if (model.MaxStock != null && model.MaxStock < model.MinStock)
            ModelState.AddModelError(nameof(model.MaxStock), "Tồn tối đa phải lớn hơn hoặc bằng tồn tối thiểu.");

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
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
                await LoadLookupsAsync();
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

    private async Task LoadLookupsAsync()
    {
        ViewBag.Categories = await lookups.CategoriesAsync();
        ViewBag.Units = await lookups.UnitsAsync();
    }
}
