using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class WarehousesController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index()
    {
        var list = await db.Warehouses.Include(w => w.Locations).OrderBy(w => w.Code).ToListAsync();
        return View(list);
    }

    [Authorize(Roles = Roles.CatalogEditors)]
    public IActionResult Create() => View("Edit", new Warehouse());

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Edit(int id)
    {
        var w = await db.Warehouses
            .Include(x => x.Locations.OrderBy(l => l.Code))
            .FirstOrDefaultAsync(x => x.Id == id);
        return w == null ? NotFound() : View(w);
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Save(Warehouse model)
    {
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        if (await db.Warehouses.AnyAsync(w => w.Code == model.Code && w.Id != model.Id))
            ModelState.AddModelError(nameof(model.Code), "Mã kho đã tồn tại.");

        if (!ModelState.IsValid)
        {
            if (model.Id != 0)
                model.Locations = await db.Locations.Where(l => l.WarehouseId == model.Id).OrderBy(l => l.Code).ToListAsync();
            return View("Edit", model);
        }

        Warehouse w;
        if (model.Id == 0)
        {
            w = new Warehouse();
            db.Warehouses.Add(w);
        }
        else
        {
            w = await db.Warehouses.FindAsync(model.Id) ?? throw new BusinessException("Không tìm thấy kho.");
        }

        w.Code = model.Code;
        w.Name = model.Name.Trim();
        w.Address = model.Address?.Trim();
        w.IsActive = model.IsActive;
        await db.SaveChangesAsync();

        TempData["Success"] = "Đã lưu thông tin kho.";
        return RedirectToAction(nameof(Edit), new { id = w.Id });
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> AddLocation(int warehouseId, string code, string? name)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code))
            TempData["Error"] = "Vui lòng nhập mã vị trí.";
        else if (await db.Locations.AnyAsync(l => l.WarehouseId == warehouseId && l.Code == code))
            TempData["Error"] = $"Vị trí {code} đã có trong kho này.";
        else
        {
            db.Locations.Add(new Location { WarehouseId = warehouseId, Code = code, Name = name?.Trim() });
            await db.SaveChangesAsync();
            TempData["Success"] = $"Đã thêm vị trí {code}.";
        }
        return RedirectToAction(nameof(Edit), new { id = warehouseId });
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> DeleteLocation(int id)
    {
        var l = await db.Locations.FindAsync(id);
        if (l == null) return NotFound();

        var used = await db.Inventory.AnyAsync(i => i.LocationId == id)
                   || await db.GoodsReceiptLines.AnyAsync(x => x.LocationId == id)
                   || await db.GoodsIssueLines.AnyAsync(x => x.LocationId == id);
        if (used)
        {
            l.IsActive = false;
            TempData["Success"] = $"Vị trí {l.Code} đã có giao dịch nên chỉ được ngừng sử dụng.";
        }
        else
        {
            db.Locations.Remove(l);
            TempData["Success"] = $"Đã xóa vị trí {l.Code}.";
        }
        await db.SaveChangesAsync();
        return RedirectToAction(nameof(Edit), new { id = l.WarehouseId });
    }
}
