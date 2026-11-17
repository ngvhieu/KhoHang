using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class UnitsController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index() =>
        View(await db.Units.OrderBy(u => u.Name).ToListAsync());

    [Authorize(Roles = Roles.CatalogEditors)]
    public IActionResult Create() => View("Edit", new Unit());

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Edit(int id)
    {
        var u = await db.Units.FindAsync(id);
        return u == null ? NotFound() : View(u);
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Save(Unit model)
    {
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        if (await db.Units.AnyAsync(u => u.Code == model.Code && u.Id != model.Id))
            ModelState.AddModelError(nameof(model.Code), "Mã đơn vị đã tồn tại.");

        if (!ModelState.IsValid)
            return View("Edit", model);

        if (model.Id == 0)
        {
            db.Units.Add(new Unit { Code = model.Code, Name = model.Name.Trim() });
        }
        else
        {
            var u = await db.Units.FindAsync(model.Id);
            if (u == null) return NotFound();
            u.Code = model.Code;
            u.Name = model.Name.Trim();
        }

        await db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu đơn vị tính.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Delete(int id)
    {
        var u = await db.Units.FindAsync(id);
        if (u == null) return NotFound();

        if (await db.Products.AnyAsync(p => p.UnitId == id))
        {
            TempData["Error"] = "Đơn vị đang được dùng cho hàng hóa, không xóa được.";
        }
        else
        {
            db.Units.Remove(u);
            await db.SaveChangesAsync();
            TempData["Success"] = "Đã xóa đơn vị tính.";
        }
        return RedirectToAction(nameof(Index));
    }
}
