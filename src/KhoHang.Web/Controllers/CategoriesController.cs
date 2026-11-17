using KhoHang.Web.Data;
using KhoHang.Web.Infrastructure;
using KhoHang.Web.Models;
using KhoHang.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KhoHang.Web.Controllers;

public class CategoriesController(AppDbContext db, LookupService lookups) : Controller
{
    public async Task<IActionResult> Index()
    {
        var list = await db.Categories.Include(c => c.Parent).OrderBy(c => c.Name).ToListAsync();
        return View(list);
    }

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Create()
    {
        ViewBag.Parents = await lookups.CategoriesAsync();
        return View("Edit", new Category());
    }

    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await db.Categories.FindAsync(id);
        if (c == null) return NotFound();
        ViewBag.Parents = await lookups.CategoriesAsync(id);
        return View(c);
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Save(Category model)
    {
        if (model.Id != 0 && model.ParentId == model.Id)
            ModelState.AddModelError(nameof(model.ParentId), "Nhóm cha không được là chính nó.");

        if (!ModelState.IsValid)
        {
            ViewBag.Parents = await lookups.CategoriesAsync(model.Id == 0 ? null : model.Id);
            return View("Edit", model);
        }

        if (model.Id == 0)
        {
            db.Categories.Add(new Category { Name = model.Name.Trim(), ParentId = model.ParentId });
        }
        else
        {
            var c = await db.Categories.FindAsync(model.Id);
            if (c == null) return NotFound();
            c.Name = model.Name.Trim();
            c.ParentId = model.ParentId;
        }

        await db.SaveChangesAsync();
        TempData["Success"] = "Đã lưu nhóm hàng.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = Roles.CatalogEditors)]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await db.Categories.FindAsync(id);
        if (c == null) return NotFound();

        if (await db.Products.AnyAsync(p => p.CategoryId == id) || await db.Categories.AnyAsync(x => x.ParentId == id))
        {
            TempData["Error"] = "Nhóm đang có hàng hóa hoặc nhóm con, không xóa được.";
        }
        else
        {
            db.Categories.Remove(c);
            await db.SaveChangesAsync();
            TempData["Success"] = "Đã xóa nhóm hàng.";
        }
        return RedirectToAction(nameof(Index));
    }
}
